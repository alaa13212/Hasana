using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class TaskReviewers(HasanaDbContext db, ITeamRights rights) : ITaskReviewers
{
    public Task<IReadOnlyList<PersonSummary>> ReadEligibleAsync(TaskItem task, CancellationToken cancellationToken) =>
        ReadEligibleAsync([task.Project.TeamId, task.AssigningTeamId], cancellationToken);

    public Task<IReadOnlyList<PersonSummary>> ReadEligibleAsync(long teamId, CancellationToken cancellationToken) => ReadEligibleAsync([teamId], cancellationToken);

    public Task<IReadOnlyList<long>> ReadUnableAsync(long teamId, IReadOnlyCollection<Person> people, CancellationToken cancellationToken) => ReadUnableAsync([teamId], people, cancellationToken);

    public Task<IReadOnlyList<long>> ReadUnableAsync(TaskItem task, IReadOnlyCollection<Person> people, CancellationToken cancellationToken) =>
        ReadUnableAsync([task.Project.TeamId, task.AssigningTeamId], people, cancellationToken);

    public async Task<ReviewRequirement> ReadRequirementAsync(TaskItem task, CancellationToken cancellationToken)
    {
        List<long> required = await db.ProjectRequiredReviewers.AsNoTracking()
            .Where(rule => rule.ProjectId == task.ProjectId)
            .OrderBy(rule => rule.PersonId)
            .Select(rule => rule.PersonId)
            .ToListAsync(cancellationToken);
        if (required.Count == 0)
            return new ReviewRequirement(required, new HashSet<long>());

        List<Person> asked = await db.People.AsNoTracking()
            .Where(person => required.Contains(person.Id)
                             || db.ReviewReviewers.Any(reviewer => reviewer.PersonId == person.Id && reviewer.StandsInForIds.Count > 0 && reviewer.Deliverable.Review.TaskId == task.Id))
            .ToListAsync(cancellationToken);
        return new ReviewRequirement(required, asked.Select(person => person.Id).Except(await ReadUnableAsync(task, asked, cancellationToken)).ToHashSet());
    }

    public async Task RequireAbleAsync(AskedPeople asked, CancellationToken cancellationToken)
    {
        if (asked.PersonIds.Count == 0)
            return;

        await db.HoldPeopleSharedAsync(asked.PersonIds.ToArray(), cancellationToken);
        List<Person> people = await db.People.AsNoTracking().Where(person => asked.PersonIds.Contains(person.Id)).OrderBy(person => person.Name).ThenBy(person => person.Id).ToListAsync(cancellationToken);
        if (people.Count != asked.PersonIds.Distinct().Count())
            throw new RefusedException(Refusal.UnknownPerson);

        RefuseFor(Refusal.AskedPersonDeactivated, people.Where(person => person.IsDeactivated));
        List<long> barred = await ReadBarredGuestsAsync(asked.TeamIds, db.TeamMemberships.Where(membership => asked.PersonIds.Contains(membership.PersonId)), cancellationToken);
        RefuseFor(asked.GuestRefusal, people.Where(person => barred.Contains(person.Id)));
    }

    public async Task<ReviewerBar?> FindBarAsync(TaskItem task, long personId, CancellationToken cancellationToken)
    {
        if (!await db.People.AnyAsync(person => person.Id == personId && person.DeactivatedAt == null, cancellationToken))
            return ReviewerBar.Deactivated;

        List<long> barred = await ReadBarredGuestsAsync([task.Project.TeamId, task.AssigningTeamId], db.TeamMemberships.Where(membership => membership.PersonId == personId), cancellationToken);
        return barred.Count > 0 ? ReviewerBar.Guest : null;
    }

    public async Task<IReadOnlyList<PersonSummary>> ReadDirectCandidatesAsync(TaskItem task, long authorId, CancellationToken cancellationToken)
    {
        IReadOnlyList<PersonSummary> eligible = await ReadEligibleAsync(task, cancellationToken);
        HashSet<long> allowed = [.. await ReadNearIdsAsync(authorId, cancellationToken)];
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

    public async Task<IReadOnlySet<long>> ReadNearIdsAsync(long authorId, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        WorkspaceStanding standing = await db.ReadStandingAsync(authorId, cancellationToken);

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

        return allowed;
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
        await RequireAbleAsync(new AskedPeople([validation.TargetId], [], Refusal.ReviewReviewerNotAllowed), cancellationToken);
        IReadOnlyList<PersonSummary> candidates = await ReadTeamCandidatesAsync(task,
            new TeamRoutingTarget(validation.TeamId, validation.AuthorId, validation.ExcludedIds),
            cancellationToken);
        if (candidates.All(person => person.Id != validation.TargetId))
            throw new RefusedException(Refusal.ReviewReviewerNotAllowed);

        return await db.Teams.Where(team => team.Id == validation.TeamId).Select(team => team.Name).SingleAsync(cancellationToken);
    }

    /// <summary>Refuses with <paramref name="reason" /> and the names of <paramref name="people" /> when there are any.</summary>
    private static void RefuseFor(Refusal reason, IEnumerable<Person> people)
    {
        List<string> names = people.Select(person => person.Name).ToList();
        if (names.Count > 0)
            throw new PeopleRefusedException(new PeopleRefusal(reason, names));
    }

    /// <summary>The ids of those of <paramref name="people" /> who are deactivated or Guests of one of the teams with <paramref name="teamIds" /> who may not review its work.</summary>
    private async Task<IReadOnlyList<long>> ReadUnableAsync(long[] teamIds, IReadOnlyCollection<Person> people, CancellationToken cancellationToken)
    {
        if (people.Count == 0)
            return [];

        long[] ids = people.Select(person => person.Id).ToArray();
        List<long> barred = await ReadBarredGuestsAsync(teamIds, db.TeamMemberships.Where(membership => ids.Contains(membership.PersonId)), cancellationToken);
        return people.Where(person => person.IsDeactivated || barred.Contains(person.Id)).Select(person => person.Id).ToList();
    }

    /// <summary>The active people who are not Guests of one of the teams with <paramref name="teamIds" /> who may not review its work, by name.</summary>
    private async Task<IReadOnlyList<PersonSummary>> ReadEligibleAsync(long[] teamIds, CancellationToken cancellationToken)
    {
        List<long> barred = await ReadBarredGuestsAsync(teamIds, db.TeamMemberships, cancellationToken);
        List<Person> people = await db.People.AsNoTracking()
            .Where(person => person.DeactivatedAt == null && !barred.Contains(person.Id))
            .OrderBy(person => person.Name).ThenBy(person => person.Id)
            .ToListAsync(cancellationToken);
        return people.Select(PersonSummary.From).ToList();
    }

    /// <summary>The ids of the people who, by one of <paramref name="memberships" />, are Guests of one of the teams with <paramref name="teamIds" /> and so may not review its work.</summary>
    private async Task<List<long>> ReadBarredGuestsAsync(long[] teamIds, IQueryable<TeamMembership> memberships, CancellationToken cancellationToken)
    {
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
        task.PersonIdBefore(authorId, await db.ReadHandOffsAsync(task.Id, cancellationToken));
}
