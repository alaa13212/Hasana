using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class TaskReviewers(HasanaDbContext db, ITeamRights rights, ISharedReads reads) : ITaskReviewers
{
    public async Task<IReadOnlyList<PersonSummary>> ReadEligibleAsync(TaskItem task, CancellationToken cancellationToken)
    {
        List<long> barred = await ReadBarredGuestsAsync(task, db.TeamMemberships, cancellationToken);
        List<Person> people = await db.People.AsNoTracking()
            .Where(person => person.DeactivatedAt == null && !barred.Contains(person.Id))
            .OrderBy(person => person.Name).ThenBy(person => person.Id)
            .ToListAsync(cancellationToken);
        return people.Select(PersonSummary.From).ToList();
    }

    public async Task<ReviewerBar?> FindBarAsync(TaskItem task, long personId, CancellationToken cancellationToken)
    {
        if (!await db.People.AnyAsync(person => person.Id == personId && person.DeactivatedAt == null, cancellationToken))
            return ReviewerBar.Deactivated;

        List<long> barred = await ReadBarredGuestsAsync(task, db.TeamMemberships.Where(membership => membership.PersonId == personId), cancellationToken);
        return barred.Count > 0 ? ReviewerBar.Guest : null;
    }

    public async Task<IReadOnlyList<PersonSummary>> ReadDirectCandidatesAsync(TaskItem task, long authorId, CancellationToken cancellationToken)
    {
        IReadOnlyList<PersonSummary> eligible = await ReadEligibleAsync(task, cancellationToken);
        TeamTree tree = await reads.ReadTeamTreeAsync(db, cancellationToken);
        WorkspaceStanding standing = await reads.ReadStandingAsync(db, authorId, cancellationToken);

        HashSet<long> ownTeams = tree.TeamIds
            .Where(teamId => (standing.Roles.TryGetValue(teamId, out TeamRole role) && role != TeamRole.Guest)
                             || tree.RightsIn(teamId, standing).Has(TeamRight.Dispatch))
            .ToHashSet();
        HashSet<long> ancestorTeams = standing.Roles
            .Where(pair => pair.Value != TeamRole.Guest)
            .SelectMany(pair => tree.AncestorsOf(pair.Key))
            .ToHashSet();

        HashSet<long> allowed = new();
        if (ownTeams.Count > 0)
        {
            List<long> teammates = await db.TeamMemberships.AsNoTracking()
                .Where(membership => ownTeams.Contains(membership.TeamId) && membership.Role != TeamRole.Guest)
                .Select(membership => membership.PersonId)
                .ToListAsync(cancellationToken);
            allowed.UnionWith(teammates);
        }

        if (ancestorTeams.Count > 0)
        {
            List<long> leadersAbove = await db.TeamMemberships.AsNoTracking()
                .Where(membership => ancestorTeams.Contains(membership.TeamId)
                                     && (membership.Role == TeamRole.Lead || membership.Role == TeamRole.Dispatcher))
                .Select(membership => membership.PersonId)
                .ToListAsync(cancellationToken);
            allowed.UnionWith(leadersAbove);
        }

        if (task.RequesterId is { } requesterId)
            allowed.Add(requesterId);

        if (await PersonBeforeInChainAsync(task, authorId, cancellationToken) is { } beforeId)
            allowed.Add(beforeId);

        List<long> required = await db.ProjectRequiredReviewers.AsNoTracking()
            .Where(rule => rule.ProjectId == task.ProjectId)
            .Select(rule => rule.PersonId)
            .ToListAsync(cancellationToken);
        allowed.UnionWith(required);

        return eligible.Where(person => person.Id != authorId && allowed.Contains(person.Id)).ToList();
    }

    public async Task<long?> FindSuggestedAsync(TaskItem task, ReviewAsking asking, CancellationToken cancellationToken)
    {
        HashSet<long> allowed = asking.Candidates.Select(person => person.Id).ToHashSet();
        if (task.RequesterId is { } requesterId && allowed.Contains(requesterId))
            return requesterId;

        List<long> lastAsked = await db.ReviewRounds.AsNoTracking()
            .Where(round => round.AuthorId == asking.AuthorId && round.Deliverable.Review.Task.ProjectId == task.ProjectId && round.Deliverable.Reviewers.Any(reviewer => !reviewer.IsRequired))
            .OrderByDescending(round => round.SubmittedAt).ThenByDescending(round => round.Id)
            .Take(1)
            .SelectMany(round => round.Deliverable.Reviewers.Where(reviewer => !reviewer.IsRequired).Select(reviewer => reviewer.PersonId))
            .ToListAsync(cancellationToken);
        List<long> leads = await db.TeamMemberships.AsNoTracking()
            .Where(membership => membership.TeamId == task.Project.TeamId && membership.Role == TeamRole.Lead)
            .OrderBy(membership => membership.Person.Name).ThenBy(membership => membership.PersonId)
            .Select(membership => membership.PersonId)
            .ToListAsync(cancellationToken);
        return lastAsked.Order().Select(personId => (long?)personId).Append(task.Project.OwnerId).Concat(leads.Select(personId => (long?)personId))
            .FirstOrDefault(personId => personId is { } id && allowed.Contains(id));
    }

    public async Task<IReadOnlyList<PersonSummary>> ReadTeamCandidatesAsync(TaskItem task, TeamRoutingTarget target, CancellationToken cancellationToken)
    {
        IReadOnlyList<PersonSummary> eligible = await ReadEligibleAsync(task, cancellationToken);
        HashSet<long> members = (await db.TeamMemberships.AsNoTracking()
            .Where(membership => membership.TeamId == target.TeamId && membership.Role != TeamRole.Guest)
            .Select(membership => membership.PersonId)
            .ToListAsync(cancellationToken)).ToHashSet();
        return eligible.Where(person => person.Id != target.AuthorId && !target.ExcludedIds.Contains(person.Id) && members.Contains(person.Id)).ToList();
    }

    public async Task<IReadOnlyList<PersonSummary>> ReadHandCandidatesAsync(TaskItem task, HandTarget target, CancellationToken cancellationToken)
    {
        IReadOnlyList<PersonSummary> eligible = await ReadEligibleAsync(task, cancellationToken);
        long[] teamIds = target.RoutedTeamId is { } routedTeamId
            ? [routedTeamId]
            : await db.TeamMemberships.AsNoTracking()
                .Where(membership => membership.PersonId == target.PersonId)
                .Select(membership => membership.TeamId)
                .ToArrayAsync(cancellationToken);
        if (teamIds.Length == 0)
            return [];

        HashSet<long> teammates = (await db.TeamMemberships.AsNoTracking()
            .Where(membership => teamIds.Contains(membership.TeamId) && membership.Role != TeamRole.Guest)
            .Select(membership => membership.PersonId)
            .ToListAsync(cancellationToken)).ToHashSet();
        return eligible.Where(person => person.Id != target.PersonId
                                        && person.Id != target.AuthorId
                                        && !target.ExcludedIds.Contains(person.Id)
                                        && teammates.Contains(person.Id)).ToList();
    }

    public async Task<string> PrepareRoutingAsync(TaskItem task, RoutingValidation validation, CancellationToken cancellationToken)
    {
        if (!await db.People.AnyAsync(person => person.Id == validation.TargetId && person.DeactivatedAt == null, cancellationToken))
            throw new RefusedException(Refusal.UnknownPerson);

        IReadOnlyList<PersonSummary> candidates = await ReadTeamCandidatesAsync(task,
            new TeamRoutingTarget(validation.TeamId, validation.AuthorId, validation.ExcludedIds),
            cancellationToken);
        if (candidates.All(person => person.Id != validation.TargetId))
            throw new RefusedException(Refusal.ReviewReviewerNotAllowed);

        return await db.Teams.Where(team => team.Id == validation.TeamId).Select(team => team.Name).SingleAsync(cancellationToken);
    }

    /// <summary>The ids of the people who, by one of <paramref name="memberships" />, are Guests of the owning or assigning team of <paramref name="task" /> and so may not review it.</summary>
    private async Task<List<long>> ReadBarredGuestsAsync(TaskItem task, IQueryable<TeamMembership> memberships, CancellationToken cancellationToken)
    {
        long[] teamIds = [task.Project.TeamId, task.AssigningTeamId];
        List<TeamMembership> guests = await memberships.AsNoTracking()
            .Where(membership => teamIds.Contains(membership.TeamId) && membership.Role == TeamRole.Guest)
            .ToListAsync(cancellationToken);
        List<long> barred = new();
        foreach (TeamMembership seat in guests)
        {
            if (!VerdictRule.MayReview(await rights.GetAsync(seat.PersonId, seat.TeamId, cancellationToken)))
                barred.Add(seat.PersonId);
        }

        return barred;
    }

    private async Task<long?> PersonBeforeInChainAsync(TaskItem task, long authorId, CancellationToken cancellationToken) =>
        task.PersonIdBefore(authorId, await db.HandOffs.AsNoTracking().Where(handOff => handOff.TaskId == task.Id).ToListAsync(cancellationToken));
}
