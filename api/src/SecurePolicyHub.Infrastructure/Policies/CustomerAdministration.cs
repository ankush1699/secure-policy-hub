using Microsoft.EntityFrameworkCore;
using SecurePolicyHub.Application;
using SecurePolicyHub.Application.Admin;
using SecurePolicyHub.Domain;
using SecurePolicyHub.Infrastructure.Auditing;

namespace SecurePolicyHub.Infrastructure.Policies;

internal sealed class CustomerAdministration(AppDbContext db, AuditLog audit) : ICustomerAdministration
{
    public async Task<PagedResult<CustomerAssignment>> ListAsync(PageRequest page, CancellationToken cancellationToken)
    {
        var customers = from customer in db.Customers
                        join user in db.Users on customer.UserId equals user.Id
                        join agent in db.Users on customer.AgentId equals agent.Id into agents
                        from agent in agents.DefaultIfEmpty()
                        orderby user.FullName, customer.Id
                        select new CustomerAssignment(customer.Id, user.FullName, user.Email!, customer.AgentId, agent!.FullName);

        return new PagedResult<CustomerAssignment>(
            await customers.Skip(page.Skip).Take(page.PageSize).ToListAsync(cancellationToken),
            page.Page, page.PageSize, await db.Customers.CountAsync(cancellationToken));
    }

    public async Task<bool> AssignAgentAsync(Guid customerId, Guid agentId, CancellationToken cancellationToken)
    {
        var customer = await db.Customers.SingleOrDefaultAsync(c => c.Id == customerId, cancellationToken);
        if (customer is null)
        {
            return false;
        }

        var agent = await db.UserProfiles(db.Users.Where(user => user.Id == agentId)).SingleOrDefaultAsync(cancellationToken);
        if (agent?.Role != Roles.Agent)
        {
            throw new RuleViolationException("The chosen user is not an agent.");
        }

        customer.AssignTo(agentId);
        audit.Add("AssignAgent", Subjects.Customer, customerId, $"Agent {agentId}");
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
