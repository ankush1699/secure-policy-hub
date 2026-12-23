using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Domain.Claims;
using SecurePolicyHub.Domain.Policies;
using SecurePolicyHub.Infrastructure;
using SecurePolicyHub.Infrastructure.Identity;

namespace SecurePolicyHub.Migrator;

/// <summary>
/// Invented people, policies and claims for trying the app. Runs only in Development, because all
/// accounts share one password. The records go through the same domain methods as real ones.
/// </summary>
public sealed class DemoData(
    AppDbContext db,
    UserManager<AppUser> users,
    IConfiguration configuration,
    IHostEnvironment environment,
    TimeProvider time,
    ILogger<DemoData> logger)
{
    public async Task AddAsync(CancellationToken cancellationToken)
    {
        var password = configuration["Demo:Password"];
        if (!environment.IsDevelopment() || string.IsNullOrEmpty(password)
            || await users.FindByNameAsync(EmailOf("carla")) is not null)
        {
            return;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var anna = await AddUserAsync("Anna Agent", Roles.Agent, password);
        var alex = await AddUserAsync("Alex Agent", Roles.Agent, password);
        var ada = await AddUserAsync("Ada Adjuster", Roles.Adjuster, password);
        var amir = await AddUserAsync("Amir Adjuster", Roles.Adjuster, password);
        var carla = await AddCustomerAsync("Carla Customer", anna, password);
        var chris = await AddCustomerAsync("Chris Customer", anna, password);
        var chen = await AddCustomerAsync("Chen Customer", alex, password);

        var home = AddPolicy(carla, PolicyType.Home, premium: 480, coverage: 50_000, PolicyStatus.Active);
        var auto = AddPolicy(carla, PolicyType.Auto, premium: 720, coverage: 20_000, PolicyStatus.Active);
        AddPolicy(carla, PolicyType.Travel, premium: 90, coverage: 5_000, PolicyStatus.Quoted);
        var liability = AddPolicy(chris, PolicyType.Liability, premium: 310, coverage: 100_000, PolicyStatus.Active);
        AddPolicy(chris, PolicyType.Auto, premium: 650, coverage: 15_000, PolicyStatus.Cancelled);
        var travel = AddPolicy(chen, PolicyType.Travel, premium: 120, coverage: 8_000, PolicyStatus.Active);
        AddPolicy(chen, PolicyType.Home, premium: 510, coverage: 60_000, PolicyStatus.Draft);
        await db.SaveChangesAsync(cancellationToken);

        await AddClaimAsync(auto, 1_850, daysAgo: 40, "Hail damaged the roof and hood.", claim =>
        {
            claim.StartReview(ada);
            claim.Approve(ada, DaysAgo(33));
            claim.MarkPaid(ada, DaysAgo(30));
        });
        await AddClaimAsync(home, 14_500, daysAgo: 12, "A burst pipe flooded the kitchen.", claim =>
        {
            claim.StartReview(ada);
            claim.Approve(ada, DaysAgo(8));
        });
        await AddClaimAsync(home, 900, daysAgo: 2, "A storm broke two windows.", _ => { });
        await AddClaimAsync(liability, 3_200, daysAgo: 25, "A visitor slipped on the stairs.", claim =>
        {
            claim.StartReview(amir);
            claim.Reject(amir, "The report does not show an injury.", DaysAgo(20));
        });
        await AddClaimAsync(travel, 640, daysAgo: 5, "The airline lost a suitcase.", claim => claim.StartReview(amir));
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Added demo accounts, policies and claims.");
    }

    private static string EmailOf(string firstName) => $"{firstName}@demo.example.test";

    private async Task<Guid> AddUserAsync(string fullName, string role, string password)
    {
        var email = EmailOf(fullName.Split(' ')[0].ToLowerInvariant());
        var user = new AppUser { Id = Guid.CreateVersion7(), UserName = email, Email = email, FullName = fullName };
        (await users.CreateAsync(user, password)).ThrowIfFailed();
        (await users.AddToRoleAsync(user, role)).ThrowIfFailed();
        return user.Id;
    }

    private async Task<Customer> AddCustomerAsync(string fullName, Guid agent, string password)
    {
        var customer = Customer.For(await AddUserAsync(fullName, Roles.Customer, password));
        customer.AssignTo(agent);
        db.Customers.Add(customer);
        return customer;
    }

    private Policy AddPolicy(Customer customer, PolicyType type, decimal premium, decimal coverage, PolicyStatus status)
    {
        var start = DateOnly.FromDateTime(DaysAgo(90).UtcDateTime);
        var policy = Policy.Draft(
            RandomNumbers.New("POL"), customer.Id, new PolicyTerms(type, premium, coverage, start, start.AddYears(1)), DaysAgo(95));
        if (status != PolicyStatus.Draft)
        {
            policy.Quote();
        }

        if (status is PolicyStatus.Active or PolicyStatus.Cancelled)
        {
            policy.Activate(start);
        }

        if (status == PolicyStatus.Cancelled)
        {
            policy.Cancel(start);
        }

        db.Policies.Add(policy);
        return policy;
    }

    private async Task AddClaimAsync(Policy policy, decimal amount, int daysAgo, string description, Action<Claim> handle)
    {
        var submitted = DaysAgo(daysAgo);
        var claim = Claim.Submit(
            RandomNumbers.New("CLM"), policy.Id, policy.CustomerId, amount, DateOnly.FromDateTime(submitted.UtcDateTime),
            description, Guid.NewGuid().ToString(), new byte[32], submitted);
        handle(claim);
        db.Claims.Add(claim);
        await db.SaveChangesAsync();
        if (claim.Status != ClaimStatus.Rejected)
        {
            await db.Policies.Where(p => p.Id == policy.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(p => p.ClaimedAmount, p => p.ClaimedAmount + amount));
        }
    }

    private DateTimeOffset DaysAgo(int days) => time.GetUtcNow().AddDays(-days);
}
