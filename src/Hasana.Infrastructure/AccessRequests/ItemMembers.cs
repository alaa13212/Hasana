using Hasana.Domain.AccessRequests;
using Hasana.Domain.Goals;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.AccessRequests;

internal sealed class ItemMembers(HasanaDbContext db, IAccessRequestSettling settling) : IItemMembers
{
    public Task<bool> AddAsync(AccessItem item, long personId, CancellationToken cancellationToken) => item.Kind switch
    {
        AccessItemKind.Project => AddToProjectAsync(item.Id, personId, cancellationToken),
        AccessItemKind.Portfolio => AddToPortfolioAsync(item.Id, personId, cancellationToken),
        AccessItemKind.Goal => AddToGoalAsync(item.Id, personId, cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(item), item.Kind, null),
    };

    public async Task<bool> AddToProjectAsync(long projectId, long personId, CancellationToken cancellationToken)
    {
        if (await db.ProjectMembers.AnyAsync(member => member.ProjectId == projectId && member.PersonId == personId, cancellationToken))
            return false;

        db.ProjectMembers.Add(new ProjectMember { ProjectId = projectId, PersonId = personId });
        await settling.SettleMemberAsync(personId, AccessItem.OfProject(projectId), cancellationToken);
        return true;
    }

    public async Task<bool> AddToPortfolioAsync(long portfolioId, long personId, CancellationToken cancellationToken)
    {
        if (await db.PortfolioMembers.AnyAsync(member => member.PortfolioId == portfolioId && member.PersonId == personId, cancellationToken))
            return false;

        db.PortfolioMembers.Add(new PortfolioMember { PortfolioId = portfolioId, PersonId = personId });
        await settling.SettleMemberAsync(personId, AccessItem.OfPortfolio(portfolioId), cancellationToken);
        return true;
    }

    public async Task<bool> AddToGoalAsync(long goalId, long personId, CancellationToken cancellationToken)
    {
        if (await db.GoalMembers.AnyAsync(member => member.GoalId == goalId && member.PersonId == personId, cancellationToken))
            return false;

        db.GoalMembers.Add(new GoalMember { GoalId = goalId, PersonId = personId });
        await settling.SettleMemberAsync(personId, AccessItem.OfGoal(goalId), cancellationToken);
        return true;
    }
}
