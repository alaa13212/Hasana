using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class TaskReviewers(HasanaDbContext db, ITeamRights rights) : ITaskReviewers
{
    public async Task<IReadOnlyList<PersonSummary>> ReadEligibleAsync(TaskItem task, CancellationToken cancellationToken)
    {
        long[] teamIds = [task.Project.TeamId, task.AssigningTeamId];
        List<TeamMembership> guests = await db.TeamMemberships.AsNoTracking()
            .Where(membership => teamIds.Contains(membership.TeamId) && membership.Role == TeamRole.Guest)
            .ToListAsync(cancellationToken);
        List<long> barred = new();
        foreach (TeamMembership seat in guests)
        {
            if (!VerdictRule.MayReview(await rights.GetAsync(seat.PersonId, seat.TeamId, cancellationToken)))
                barred.Add(seat.PersonId);
        }

        List<Person> people = await db.People.AsNoTracking()
            .Where(person => person.DeactivatedAt == null && !barred.Contains(person.Id))
            .OrderBy(person => person.Name).ThenBy(person => person.Id)
            .ToListAsync(cancellationToken);
        return people.Select(PersonSummary.From).ToList();
    }

    public async Task<IReadOnlyList<PersonSummary>> ReadDirectCandidatesAsync(TaskItem task, long authorId, CancellationToken cancellationToken)
    {
        IReadOnlyList<PersonSummary> eligible = await ReadEligibleAsync(task, cancellationToken);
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

    private async Task<long?> PersonBeforeInChainAsync(TaskItem task, long authorId, CancellationToken cancellationToken)
    {
        List<long> handOffs = await db.HandOffs.AsNoTracking()
            .Where(handOff => handOff.TaskId == task.Id)
            .OrderBy(handOff => handOff.Id)
            .Select(handOff => handOff.PersonId)
            .ToListAsync(cancellationToken);
        List<long> chain = new();
        foreach (long? id in handOffs.Select(personId => (long?)personId).Prepend(task.RequesterId).Append(task.AssigneeId))
        {
            if (id is { } personId && chain.LastOrDefault() != personId)
                chain.Add(personId);
        }

        int authorIndex = chain.IndexOf(authorId);
        if (authorIndex > 0)
            return chain[authorIndex - 1];

        return task.AssigneeId is not null && chain.Count >= 2 ? chain[^2] : null;
    }
}
