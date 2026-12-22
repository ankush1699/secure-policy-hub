using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SecurePolicyHub.Application;
using SecurePolicyHub.Application.Claims;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Domain.Claims;
using SecurePolicyHub.Domain.Policies;
using SecurePolicyHub.Infrastructure.Auditing;
using SecurePolicyHub.Infrastructure.Database;

namespace SecurePolicyHub.Infrastructure.Claims;

internal sealed class ClaimService(
    AppDbContext db, IDocumentStore documents, AuditLog audit, TimeProvider time) : IClaimService
{
    public async Task<PagedResult<ClaimDetails>> ListAsync(
        Caller caller, ClaimStatus? status, PageRequest page, CancellationToken cancellationToken)
    {
        var claims = VisibleTo(caller).Where(claim => status == null || claim.Status == status);
        var rows = await LoadAsync(
            claims.OrderByDescending(claim => claim.SubmittedAt).ThenByDescending(claim => claim.Id)
                .Skip(page.Skip).Take(page.PageSize),
            cancellationToken);
        return new PagedResult<ClaimDetails>(rows, page.Page, page.PageSize, await claims.CountAsync(cancellationToken));
    }

    public async Task<ClaimDetails?> FindAsync(Caller caller, Guid id, CancellationToken cancellationToken) =>
        (await LoadAsync(VisibleTo(caller).Where(claim => claim.Id == id), cancellationToken)).SingleOrDefault();

    public async Task<ClaimDetails?> SubmitAsync(Caller caller, NewClaim request, CancellationToken cancellationToken)
    {
        var customerId = caller.Role != Roles.Customer ? null : await db.Policies
            .Where(policy => policy.Id == request.PolicyId && policy.Status != PolicyStatus.Draft)
            .Join(db.Customers, policy => policy.CustomerId, customer => customer.Id, (_, customer) => customer)
            .Where(customer => customer.UserId == caller.UserId)
            .Select(customer => (Guid?)customer.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (customerId is not { } owner)
        {
            return null;
        }

        var hash = Fingerprint(request);
        if (await FindEarlierAsync(owner, request.IdempotencyKey, hash, cancellationToken) is { } earlier)
        {
            return await FindAsync(caller, earlier, cancellationToken);
        }

        var claim = Claim.Submit(
            RandomNumbers.New("CLM"), request.PolicyId, owner, request.Amount, request.IncidentDate,
            request.Description, request.IdempotencyKey, hash, time.GetUtcNow());

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            db.Claims.Add(claim);
            audit.Add("SubmitClaim", Subjects.Claim, claim.Id);
            await db.SaveChangesAsync(cancellationToken);
            await ReserveCoverageAsync(claim, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.IsUniqueViolation())
        {
            // The same request arrived twice at the same moment. The other one created the claim.
            db.ChangeTracker.Clear();
            return await FindEarlierAsync(owner, request.IdempotencyKey, hash, cancellationToken) is { } first
                ? await FindAsync(caller, first, cancellationToken)
                : throw new ConflictException("Please send the claim again.");
        }

        return await FindAsync(caller, claim.Id, cancellationToken);
    }

    public async Task<ClaimDetails?> DecideAsync(
        Caller caller, Guid id, int version, ClaimAction action, string? reason, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var claim = await TrackedAsync(caller, id, cancellationToken);
        if (claim is null)
        {
            return null;
        }

        if (claim.Version != version)
        {
            throw new ConflictException();
        }

        var now = time.GetUtcNow();
        switch (action)
        {
            case ClaimAction.Review:
                claim.StartReview(caller.UserId);
                break;
            case ClaimAction.Approve:
                claim.Approve(caller.UserId, now);
                break;
            case ClaimAction.Reject:
                claim.Reject(caller.UserId, reason ?? "", now);
                break;
            case ClaimAction.Pay:
                claim.MarkPaid(caller.UserId, now);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(action), action, null);
        }

        audit.Add($"{action}Claim", Subjects.Claim, id);
        await SaveAsync(cancellationToken);
        if (action == ClaimAction.Reject)
        {
            await db.Policies.Where(policy => policy.Id == claim.PolicyId).ExecuteUpdateAsync(
                set => set.SetProperty(policy => policy.ClaimedAmount, policy => policy.ClaimedAmount - claim.Amount), cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return await FindAsync(caller, id, cancellationToken);
    }

    public async Task<ClaimDetails?> AddDocumentAsync(
        Caller caller, Guid id, CheckedDocument document, CancellationToken cancellationToken)
    {
        var claim = await TrackedAsync(caller, id, cancellationToken);
        if (claim is null)
        {
            return null;
        }

        var storageName = await documents.SaveAsync(document.Content, cancellationToken);
        try
        {
            claim.AddDocument(document.FileName, document.ContentType, document.Content.Length, storageName, time.GetUtcNow());
            audit.Add("AddDocument", Subjects.Claim, id);
            await SaveAsync(cancellationToken);
        }
        catch
        {
            documents.Delete(storageName);
            throw;
        }

        return await FindAsync(caller, id, cancellationToken);
    }

    public async Task<Stream?> OpenDocumentAsync(Caller caller, Guid id, Guid documentId, CancellationToken cancellationToken)
    {
        var storageName = await VisibleTo(caller).Where(claim => claim.Id == id)
            .SelectMany(claim => claim.Documents)
            .Where(document => document.Id == documentId)
            .Select(document => document.StorageName)
            .SingleOrDefaultAsync(cancellationToken);
        return storageName is null ? null : documents.Open(storageName);
    }

    /// <summary>
    /// Customers see their own claims. Adjusters see new claims, the ones they work on, and those
    /// waiting for a second approval, but never a claim of their own.
    /// </summary>
    private IQueryable<Claim> VisibleTo(Caller caller) => caller.Role switch
    {
        Roles.Customer => db.Claims.Where(claim =>
            db.Customers.Any(customer => customer.Id == claim.CustomerId && customer.UserId == caller.UserId)),
        Roles.Adjuster => db.Claims.Where(claim =>
            !db.Customers.Any(customer => customer.Id == claim.CustomerId && customer.UserId == caller.UserId)
            && (claim.Status == ClaimStatus.Submitted
                || claim.AdjusterId == caller.UserId
                || claim.Approvals.Any(approval => approval.AdjusterId == caller.UserId)
                || (claim.Status == ClaimStatus.UnderReview && claim.Approvals.Any()))),
        _ => db.Claims.Where(_ => false),
    };

    /// <summary>
    /// Adds the amount to the policy's total only if it still fits. Check and change are one
    /// statement, so parallel claims cannot both take the last of the coverage.
    /// </summary>
    private async Task ReserveCoverageAsync(Claim claim, CancellationToken cancellationToken)
    {
        var reserved = await db.Policies
            .Where(policy => policy.Id == claim.PolicyId
                && policy.Status == PolicyStatus.Active
                && policy.StartDate <= claim.IncidentDate
                && policy.EndDate >= claim.IncidentDate
                && policy.ClaimedAmount + claim.Amount <= policy.CoverageLimit)
            .ExecuteUpdateAsync(
                set => set.SetProperty(policy => policy.ClaimedAmount, policy => policy.ClaimedAmount + claim.Amount), cancellationToken);
        if (reserved == 1)
        {
            return;
        }

        var policy = await db.Policies.AsNoTracking().SingleAsync(p => p.Id == claim.PolicyId, cancellationToken);
        throw new RuleViolationException(policy.WhyNotCovered(claim.Amount, claim.IncidentDate));
    }

    /// <summary>One statement, so the claim and its approvals come from the same moment.</summary>
    private Task<Claim?> TrackedAsync(Caller caller, Guid id, CancellationToken cancellationToken) =>
        VisibleTo(caller).Include(claim => claim.Approvals).Include(claim => claim.Documents).AsSingleQuery()
            .SingleOrDefaultAsync(claim => claim.Id == id, cancellationToken);

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception is DbUpdateConcurrencyException || exception.IsUniqueViolation())
        {
            throw new ConflictException();
        }
    }

    private async Task<Guid?> FindEarlierAsync(Guid customerId, string key, byte[] hash, CancellationToken cancellationToken)
    {
        var earlier = await db.Claims.AsNoTracking()
            .Where(claim => claim.CustomerId == customerId && claim.IdempotencyKey == key)
            .Select(claim => new { claim.Id, claim.RequestHash })
            .SingleOrDefaultAsync(cancellationToken);
        return earlier is null || earlier.RequestHash.AsSpan().SequenceEqual(hash)
            ? earlier?.Id
            : throw new RuleViolationException("This claim was already sent with different details. Check your claims before sending a new one.");
    }

    private static byte[] Fingerprint(NewClaim claim) => SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n',
        claim.PolicyId,
        claim.Amount.ToString("0.00######", CultureInfo.InvariantCulture),
        claim.IncidentDate.ToString("O", CultureInfo.InvariantCulture),
        claim.Description.Trim())));

    private async Task<List<ClaimDetails>> LoadAsync(IQueryable<Claim> claims, CancellationToken cancellationToken)
    {
        var rows = await claims.AsNoTracking().AsSplitQuery()
            .Include(claim => claim.Approvals).Include(claim => claim.Documents)
            .ToListAsync(cancellationToken);

        var policyIds = rows.Select(claim => claim.PolicyId).Distinct().ToList();
        var numbers = await db.Policies.Where(policy => policyIds.Contains(policy.Id))
            .ToDictionaryAsync(policy => policy.Id, policy => policy.Number, cancellationToken);
        var customerIds = rows.Select(claim => claim.CustomerId).Distinct().ToList();
        var owners = await db.Customers.Where(customer => customerIds.Contains(customer.Id))
            .ToDictionaryAsync(customer => customer.Id, customer => customer.UserId, cancellationToken);
        var userIds = rows.SelectMany(claim => claim.Approvals).Select(approval => approval.AdjusterId)
            .Concat(owners.Values).Distinct().ToList();
        var names = await db.Users.Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.FullName, cancellationToken);

        return [.. rows.Select(claim => new ClaimDetails(
            claim.Id, claim.Number, claim.PolicyId, numbers[claim.PolicyId], names[owners[claim.CustomerId]],
            claim.Description, claim.IncidentDate, claim.Amount, claim.NeedsTwoApprovals, claim.Status,
            claim.SubmittedAt, claim.PaidAt, claim.Version,
            [.. claim.Approvals.OrderBy(approval => approval.DecidedAt).Select(approval => new ClaimDecisionDetails(
                approval.Decision, approval.AdjusterId, names[approval.AdjusterId], approval.Reason, approval.DecidedAt))],
            [.. claim.Documents.OrderBy(document => document.UploadedAt).Select(document => new ClaimDocumentDetails(
                document.Id, document.FileName, document.ContentType, document.Size, document.UploadedAt))],
            owners[claim.CustomerId], claim.AdjusterId))];
    }
}
