using System.Linq.Expressions;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using SecurePolicyHub.Application;
using SecurePolicyHub.Application.Policies;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Domain.Policies;

namespace SecurePolicyHub.Infrastructure.Policies;

internal sealed class PolicyService(AppDbContext db, TimeProvider time) : IPolicyService
{
    private const string NumberAlphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

    private DateOnly Today => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

    public async Task<PagedResult<PolicyDetails>> ListAsync(
        Caller caller, PolicyFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var policies = WithStatus(VisibleTo(caller), filter.Status);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            // EF Core sends the text as a parameter and escapes % and _.
            var text = filter.Search.Trim().ToLowerInvariant();
            policies = policies.Where(policy => policy.Number.ToLower().Contains(text)
                || db.Customers.Any(customer => customer.Id == policy.CustomerId
                    && db.Users.Any(user => user.Id == customer.UserId && user.FullName.ToLower().Contains(text))));
        }

        var total = await policies.CountAsync(cancellationToken);
        var rows = await Rows(Sorted(policies, filter), page).ToListAsync(cancellationToken);
        return new PagedResult<PolicyDetails>([.. rows.Select(ToDetails)], page.Page, page.PageSize, total);
    }

    public async Task<PolicyDetails?> FindAsync(Caller caller, Guid id, CancellationToken cancellationToken) =>
        await Rows(VisibleTo(caller).Where(policy => policy.Id == id)).SingleOrDefaultAsync(cancellationToken) is { } row
            ? ToDetails(row)
            : null;

    public async Task<PolicyDetails?> CreateAsync(
        Caller caller, Guid customerId, PolicyTerms terms, CancellationToken cancellationToken)
    {
        if (caller.Role != Roles.Agent
            || !await db.Customers.AnyAsync(c => c.Id == customerId && c.AgentId == caller.UserId, cancellationToken))
        {
            return null;
        }

        var policy = Policy.Draft(NewNumber(), customerId, terms, time.GetUtcNow());
        db.Policies.Add(policy);
        await db.SaveChangesAsync(cancellationToken);
        return await FindAsync(caller, policy.Id, cancellationToken);
    }

    public Task<PolicyDetails?> ChangeAsync(
        Caller caller, Guid id, int version, PolicyTerms terms, CancellationToken cancellationToken) =>
        UpdateAsync(caller, id, version, policy => policy.Change(terms), cancellationToken);

    public Task<PolicyDetails?> ChangeStatusAsync(
        Caller caller, Guid id, int version, PolicyAction action, CancellationToken cancellationToken) =>
        UpdateAsync(caller, id, version, policy =>
        {
            switch (action)
            {
                case PolicyAction.Quote:
                    policy.Quote();
                    break;
                case PolicyAction.Activate:
                    policy.Activate(Today);
                    break;
                case PolicyAction.Cancel:
                    policy.Cancel(Today);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(action), action, null);
            }
        }, cancellationToken);

    public async Task<IReadOnlyList<CustomerSummary>> ListCustomersAsync(Caller caller, CancellationToken cancellationToken) =>
        await (from customer in db.Customers
               where customer.AgentId == caller.UserId
               join user in db.Users on customer.UserId equals user.Id
               orderby user.FullName, customer.Id
               select new CustomerSummary(customer.Id, user.FullName)).ToListAsync(cancellationToken);

    /// <summary>
    /// The one place that decides which policies a caller can reach. Every query and every change
    /// starts here. An unknown role reaches nothing.
    /// </summary>
    private IQueryable<Policy> VisibleTo(Caller caller) => caller.Role switch
    {
        Roles.Customer => db.Policies.Where(policy => policy.Status != PolicyStatus.Draft
            && db.Customers.Any(customer => customer.Id == policy.CustomerId && customer.UserId == caller.UserId)),
        Roles.Agent => db.Policies.Where(policy =>
            db.Customers.Any(customer => customer.Id == policy.CustomerId && customer.AgentId == caller.UserId)),
        _ => db.Policies.Where(_ => false),
    };

    private async Task<PolicyDetails?> UpdateAsync(
        Caller caller, Guid id, int version, Action<Policy> change, CancellationToken cancellationToken)
    {
        var policy = await VisibleTo(caller).AsTracking().SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (policy is null)
        {
            return null;
        }

        if (policy.Version != version)
        {
            throw new ConflictException();
        }

        change(policy);
        try
        {
            // The UPDATE includes "WHERE Version = <the version read above>". If another request was
            // faster, it matches no row and EF Core throws.
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException();
        }

        return await FindAsync(caller, id, cancellationToken);
    }

    private IQueryable<Policy> WithStatus(IQueryable<Policy> policies, PolicyStatus? status)
    {
        var today = Today;
        return status switch
        {
            null => policies,
            PolicyStatus.Active => policies.Where(p => p.Status == PolicyStatus.Active && p.EndDate >= today),
            PolicyStatus.Expired => policies.Where(p => p.Status == PolicyStatus.Active && p.EndDate < today),
            _ => policies.Where(p => p.Status == status),
        };
    }

    private static IOrderedQueryable<Policy> Sorted(IQueryable<Policy> policies, PolicyFilter filter)
    {
        return filter.Sort switch
        {
            PolicySort.Number => By(policy => policy.Number),
            PolicySort.Premium => By(policy => policy.Premium),
            PolicySort.StartDate => By(policy => policy.StartDate),
            PolicySort.EndDate => By(policy => policy.EndDate),
            _ => By(policy => policy.CreatedAt),
        };

        // The ID breaks ties. Without it, a row could appear on two pages or on none.
        IOrderedQueryable<Policy> By<TKey>(Expression<Func<Policy, TKey>> key) => filter.Descending
            ? policies.OrderByDescending(key).ThenByDescending(policy => policy.Id)
            : policies.OrderBy(key).ThenBy(policy => policy.Id);
    }

    private IQueryable<Row> Rows(IQueryable<Policy> policies, PageRequest? page = null)
    {
        if (page is not null)
        {
            policies = policies.Skip(page.Skip).Take(page.PageSize);
        }

        return from policy in policies.AsNoTracking()
               select new Row(
                   policy,
                   db.Customers.Single(customer => customer.Id == policy.CustomerId),
                   db.Customers.Where(customer => customer.Id == policy.CustomerId)
                       .Select(customer => db.Users.Single(user => user.Id == customer.UserId).FullName).Single());
    }

    private PolicyDetails ToDetails(Row row) => new(
        row.Policy.Id,
        row.Policy.Number,
        new CustomerSummary(row.Customer.Id, row.CustomerName),
        row.Policy.StatusOn(Today),
        new PolicyTerms(row.Policy.Type, row.Policy.Premium, row.Policy.CoverageLimit, row.Policy.StartDate, row.Policy.EndDate),
        row.Policy.Version,
        row.Customer.UserId,
        row.Customer.AgentId);

    // Random and not counted up, so that a number does not reveal how many policies there are.
    private static string NewNumber() => "POL-" + RandomNumberGenerator.GetString(NumberAlphabet, 10);

    private sealed record Row(Policy Policy, Customer Customer, string CustomerName);
}
