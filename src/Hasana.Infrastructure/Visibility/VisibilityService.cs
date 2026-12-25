using Hasana.Application.Visibility;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Visibility;

internal sealed class VisibilityService(HasanaDbContext db, IChangeActor actor, ISharedReads reads) : IVisibility
{
    private static readonly TeamTree NO_TEAMS = new([]);

    public async Task<ReadScope> GetScopeAsync(CancellationToken cancellationToken) =>
        await ScopeOfAsync(actor.PersonId ?? ReadScope.NOBODY_ID, await actor.ReadStandingAsync(cancellationToken), cancellationToken);

    public async Task<ReadScope> GetScopeOfAsync(long personId, CancellationToken cancellationToken) =>
        await ScopeOfAsync(personId, await db.ReadStandingAsync(personId, cancellationToken), cancellationToken);

    public async Task<IReadOnlyList<ReadScope>> GetScopesOfAsync(IReadOnlyCollection<long> personIds, CancellationToken cancellationToken)
    {
        List<Person> people = await db.People.AsNoTracking().Where(person => personIds.Contains(person.Id)).ToListAsync(cancellationToken);
        ILookup<long, TeamMembership> memberships = (await db.TeamMemberships.AsNoTracking().Where(membership => personIds.Contains(membership.PersonId)).ToListAsync(cancellationToken))
            .ToLookup(membership => membership.PersonId);
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        return people.Select(person => new ReadScope(person.Id, ReachIn(tree, WorkspaceStanding.Of(person, memberships[person.Id])))).ToList();
    }

    public async Task<IReadOnlySet<AccessItem>> ReadableAmongAsync(ReadScope scope, IReadOnlyCollection<AccessItem> items, CancellationToken cancellationToken)
    {
        long[] projectIds = items.Select(item => item.ProjectId).OfType<long>().Distinct().ToArray();
        long[] portfolioIds = items.Select(item => item.PortfolioId).OfType<long>().Distinct().ToArray();
        long[] goalIds = items.Select(item => item.GoalId).OfType<long>().Distinct().ToArray();
        List<long> projects = projectIds.Length == 0
            ? []
            : await db.Projects.Where(scope.Projects).Where(project => projectIds.Contains(project.Id)).Select(project => project.Id).ToListAsync(cancellationToken);
        List<long> portfolios = portfolioIds.Length == 0
            ? []
            : await db.Portfolios.Where(scope.Portfolios).Where(portfolio => portfolioIds.Contains(portfolio.Id)).Select(portfolio => portfolio.Id).ToListAsync(cancellationToken);
        List<long> goals = goalIds.Length == 0
            ? []
            : await db.Goals.Where(scope.Goals).Where(goal => goalIds.Contains(goal.Id)).Select(goal => goal.Id).ToListAsync(cancellationToken);
        return new HashSet<AccessItem>([.. projects.Select(AccessItem.OfProject), .. portfolios.Select(AccessItem.OfPortfolio), .. goals.Select(AccessItem.OfGoal)]);
    }

    /// <summary>What a person with <paramref name="personId" />, or an Actor that is no person, may read with <paramref name="standing" />.</summary>
    private async Task<ReadScope> ScopeOfAsync(long personId, WorkspaceStanding standing, CancellationToken cancellationToken) =>
        new(personId, ReachIn(standing.Roles.Count == 0 ? NO_TEAMS : await reads.ReadTeamTreeAsync(db, cancellationToken), standing));

    /// <summary>What <paramref name="standing" /> lets a person read through the teams of <paramref name="tree" />.</summary>
    private static ReadReach ReachIn(TeamTree tree, WorkspaceStanding standing)
    {
        List<long> workedTeamIds = new();
        List<long> dispatchedTeamIds = new();
        foreach (long teamId in tree.TeamIds)
        {
            TeamRights rights = tree.RightsIn(teamId, standing);
            if (rights.Has(TeamRight.WorkOnProjects))
                workedTeamIds.Add(teamId);
            if (rights.Has(TeamRight.Dispatch))
                dispatchedTeamIds.Add(teamId);
        }

        return new ReadReach(standing.IsWorkspaceAdmin, tree.IsTopLead(standing), workedTeamIds, dispatchedTeamIds);
    }
}
