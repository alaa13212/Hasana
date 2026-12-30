using System.Linq.Expressions;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Visibility;

internal sealed class TaskReaders(HasanaDbContext db) : ITaskReaders
{
    public async Task<IReadOnlySet<long>> FindOutsidersAsync(long[] personIds, long taskId, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> task = db.Tasks.Where(item => item.Id == taskId);
        if (personIds.Length == 0 || await task.AnyAsync(ReadScope.ANYBODY.Tasks, cancellationToken))
            return new HashSet<long>();

        Expression<Func<Person, bool>> isReading = (await ReadingAsync(taskId, cancellationToken)).Or(FollowingBelow(taskId));
        List<long> readers = await db.People.Where(person => personIds.Contains(person.Id)).Where(isReading).Select(person => person.Id).ToListAsync(cancellationToken);
        return personIds.Except(readers).ToHashSet();
    }

    public async Task<bool> WouldGainReadersAsync(long taskId, Project project, CancellationToken cancellationToken)
    {
        if (await db.Tasks.Where(item => item.Id == taskId).AnyAsync(ReadScope.ANYBODY.Tasks, cancellationToken))
            return false;

        if (project.Visibility == ItemVisibility.Public)
            return true;

        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        IQueryable<long> gaining = SeatedIn(tree, new TeamReach([project.TeamId], []));
        Expression<Func<Person, bool>> isReading = await ReadingAsync(taskId, cancellationToken);
        return await db.People.Where(person => person.DeactivatedAt == null
                                               && (gaining.Contains(person.Id) || db.Projects.Any(item => item.Id == project.Id && item.Members.Any(member => member.PersonId == person.Id))))
            .AnyAsync(isReading.Not(), cancellationToken);
    }

    /// <summary>Whether a person reads the task with <paramref name="taskId" /> other than by following a subtask of it, when not everybody does.</summary>
    private async Task<Expression<Func<Person, bool>>> ReadingAsync(long taskId, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> line = db.Tasks.Where(item => item.Id == taskId || item.Descendants.Any(below => below.TaskId == taskId));
        IQueryable<Project> listing = db.Projects.Where(item => line.Any(task => task.ProjectId == item.Id || task.Homes.Any(home => home.ProjectId == item.Id)));
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        List<long> listingTeamIds = await listing.Select(item => item.TeamId).Distinct().ToListAsync(cancellationToken);
        List<long> holdingTeamIds = await HoldingTeamsOf(line).ToListAsync(cancellationToken);
        IQueryable<long> seated = SeatedIn(tree, new TeamReach(listingTeamIds, holdingTeamIds));
        IQueryable<long> named = NamedOn(line);
        return person => person.IsWorkspaceAdmin || seated.Contains(person.Id) || named.Contains(person.Id) || listing.Any(item => item.Members.Any(member => member.PersonId == person.Id));
    }

    /// <summary>Whether a person follows a subtask, at any depth, of the task with <paramref name="taskId" />.</summary>
    private Expression<Func<Person, bool>> FollowingBelow(long taskId) =>
        person => db.Tasks.Any(item => item.Id == taskId && item.Descendants.Any(below => below.Task.Followers.Any(follower => follower.PersonId == person.Id)));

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
