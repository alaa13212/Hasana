using Hasana.Application.Visibility;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Visibility;

internal sealed class TaskReaders(HasanaDbContext db, IVisibility visibility) : ITaskReaders
{
    /// <summary>How many people one query asks about at most.</summary>
    private const int MAX_SCOPES_AT_ONCE = 50;

    public async Task<IReadOnlySet<long>> FindOutsidersAsync(long[] personIds, long taskId, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> task = db.Tasks.Where(item => item.Id == taskId);
        if (personIds.Length == 0 || await task.AnyAsync(ReadScope.ANYBODY.Tasks, cancellationToken))
            return new HashSet<long>();

        IReadOnlyList<ReadScope> scopes = await visibility.GetScopesOfAsync(personIds, cancellationToken);
        List<long> readers = new();
        foreach (ReadScope[] some in scopes.Chunk(MAX_SCOPES_AT_ONCE))
            readers.AddRange(await some.Select(scope => task.Where(scope.Tasks).Select(_ => scope.PersonId)).Aggregate(Queryable.Concat).ToListAsync(cancellationToken));

        return personIds.Except(readers).ToHashSet();
    }

    public async Task<bool> WouldGainReadersAsync(long taskId, Project project, CancellationToken cancellationToken)
    {
        if (await db.Tasks.Where(item => item.Id == taskId).AnyAsync(ReadScope.ANYBODY.Tasks, cancellationToken))
            return false;

        if (project.Visibility == ItemVisibility.Public)
            return true;

        IQueryable<TaskItem> line = db.Tasks.Where(item => item.Id == taskId || item.Descendants.Any(below => below.TaskId == taskId));
        IQueryable<Project> listing = db.Projects.Where(item => line.Any(task => task.ProjectId == item.Id || task.Homes.Any(home => home.ProjectId == item.Id)));
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        List<long> listingTeamIds = await listing.Select(item => item.TeamId).Distinct().ToListAsync(cancellationToken);
        List<long> holdingTeamIds = await HoldingTeamsOf(line).ToListAsync(cancellationToken);
        IQueryable<long> gaining = SeatedIn(tree, new TeamReach([project.TeamId], []));
        IQueryable<long> reading = SeatedIn(tree, new TeamReach(listingTeamIds, holdingTeamIds));
        IQueryable<long> named = NamedOn(line);
        return await db.People.AnyAsync(person => person.DeactivatedAt == null && !person.IsWorkspaceAdmin
                                                                               && (gaining.Contains(person.Id) || db.Projects.Any(item => item.Id == project.Id && item.Members.Any(member => member.PersonId == person.Id)))
                                                                               && !reading.Contains(person.Id) && !named.Contains(person.Id)
                                                                               && !listing.Any(item => item.Members.Any(member => member.PersonId == person.Id)), cancellationToken);
    }

    /// <summary>The teams whose leads and Dispatchers read a task of <paramref name="line" /> as one in their team's hands: assigned to it, or awaiting its Work review or Decision.</summary>
    private static IQueryable<long> HoldingTeamsOf(IQueryable<TaskItem> line) =>
        line.Where(task => task.AssigneeTeamId != null).Select(task => task.AssigneeTeamId!.Value)
            .Union(AwaitedDeliverablesOf(line).Where(deliverable => deliverable.TeamId != null).Select(deliverable => deliverable.TeamId!.Value))
            .Union(AwaitedDecisionsOf(line).Where(round => round.TeamId != null).Select(round => round.TeamId!.Value));

    /// <summary>The people who read a task of <paramref name="line" /> for their own part in it, whatever their teams.</summary>
    private static IQueryable<long> NamedOn(IQueryable<TaskItem> line) =>
        line.Where(task => task.AssigneeId != null).Select(task => task.AssigneeId!.Value)
            .Union(line.Where(task => task.RequesterId != null).Select(task => task.RequesterId!.Value))
            .Union(line.SelectMany(task => task.Followers).Select(follower => follower.PersonId))
            .Union(AwaitedDeliverablesOf(line).SelectMany(deliverable => deliverable.Reviewers).Select(reviewer => reviewer.PersonId))
            .Union(AwaitedDecisionsOf(line).Where(round => round.DeciderId != null).Select(round => round.DeciderId!.Value));

    private static IQueryable<Deliverable> AwaitedDeliverablesOf(IQueryable<TaskItem> line) =>
        line.Where(task => task.Review != null).SelectMany(task => task.Review!.Deliverables)
            .Where(deliverable => !deliverable.Rounds.Any(round => round.EndedAt != null && round.Number == deliverable.Rounds.Count));

    private static IQueryable<DecisionRound> AwaitedDecisionsOf(IQueryable<TaskItem> line) =>
        line.SelectMany(task => task.DecisionRequests).SelectMany(decision => decision.Rounds.Where(round => round.EndedAt == null && round.Number == decision.Rounds.Count));

    /// <summary>The people whose role in the teams of <paramref name="tree" /> reaches one of those of <paramref name="reach" />.</summary>
    private IQueryable<long> SeatedIn(TeamTree tree, TeamReach reach)
    {
        long[] workedTeamIds = reach.WorkedTeamIds.ToArray();
        long[] runTeamIds = workedTeamIds.Concat(reach.DispatchedTeamIds).SelectMany(tree.SelfAndAbove).Distinct().ToArray();
        return db.TeamMemberships.Where(seat => ((seat.Role == TeamRole.Lead || seat.Role == TeamRole.Dispatcher) && runTeamIds.Contains(seat.TeamId))
                                                || (seat.Role == TeamRole.Member && workedTeamIds.Contains(seat.TeamId)))
            .Select(seat => seat.PersonId);
    }

    /// <summary>The teams whose projects are worked on, and those dispatched for.</summary>
    private readonly record struct TeamReach(IReadOnlyCollection<long> WorkedTeamIds, IReadOnlyCollection<long> DispatchedTeamIds);
}
