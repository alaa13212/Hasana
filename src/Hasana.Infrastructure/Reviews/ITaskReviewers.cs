using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Says who may give a verdict or a decision on a task.</summary>
internal interface ITaskReviewers
{
    /// <summary>The active people who may review or decide on <paramref name="task" />, which needs its project loaded, by name.</summary>
    Task<IReadOnlyList<PersonSummary>> ReadEligibleAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>The active people who may review the work of the team with <paramref name="teamId" />, by name.</summary>
    Task<IReadOnlyList<PersonSummary>> ReadEligibleAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>The ids of those of <paramref name="people" /> who may no longer review the work of the team with <paramref name="teamId" />.</summary>
    Task<IReadOnlyList<long>> ReadUnableAsync(long teamId, IReadOnlyCollection<Person> people, CancellationToken cancellationToken);

    /// <summary>The ids of those of <paramref name="people" /> who may no longer review <paramref name="task" />, which needs its project loaded.</summary>
    Task<IReadOnlyList<long>> ReadUnableAsync(TaskItem task, IReadOnlyCollection<Person> people, CancellationToken cancellationToken);

    /// <summary>
    ///     Whose Approve the owning project of <paramref name="task" />, which needs it loaded, requires, and which of them and of the stand-ins on the task may review it; nobody
    ///     may in the answer when the project requires nobody.
    /// </summary>
    Task<ReviewRequirement> ReadRequirementAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>
    ///     Holds the people of <paramref name="asked" /> until the open transaction ends and refuses unless each may review or decide, naming those who are deactivated or are
    ///     Guests of its teams.
    /// </summary>
    Task RequireAbleAsync(AskedPeople asked, CancellationToken cancellationToken);

    /// <summary>What keeps <paramref name="personId" /> out of those <see cref="ReadEligibleAsync(TaskItem, CancellationToken)" /> gives for <paramref name="task" />, which needs its project loaded; null when they are among them.</summary>
    Task<ReviewerBar?> FindBarAsync(TaskItem task, long personId, CancellationToken cancellationToken);

    /// <summary>The eligible people <paramref name="authorId" /> may name directly on <paramref name="task" /> without routing through a team.</summary>
    Task<IReadOnlyList<PersonSummary>> ReadDirectCandidatesAsync(TaskItem task, long authorId, CancellationToken cancellationToken);

    /// <summary>The ids of the people the one with <paramref name="authorId" /> may name on any task: those of the teams they are in or dispatch, no Guests, and the leads and Dispatchers of the teams above.</summary>
    Task<IReadOnlySet<long>> ReadNearIdsAsync(long authorId, CancellationToken cancellationToken);

    /// <summary>
    ///     The first of the candidates of <paramref name="asking" /> among whoever requested <paramref name="task" />, those its Author last asked for a
    ///     review in its project, the project's owner and the owning team's Leads; null when none of them is a candidate. The task needs its project loaded.
    /// </summary>
    Task<long?> FindSuggestedAsync(TaskItem task, ReviewAsking asking, CancellationToken cancellationToken);

    /// <summary>The eligible active non-Guest members of <paramref name="target" />'s team who may be routed a review or decision.</summary>
    Task<IReadOnlyList<PersonSummary>> ReadTeamCandidatesAsync(TaskItem task, TeamRoutingTarget target, CancellationToken cancellationToken);

    /// <summary>The eligible active non-Guest teammates who may be handed a deliverable review from <paramref name="target" />.</summary>
    Task<IReadOnlyList<PersonSummary>> ReadHandCandidatesAsync(TaskItem task, HandTarget target, CancellationToken cancellationToken);

    /// <summary>Validates routing to <paramref name="validation" />'s target and returns the team name.</summary>
    Task<string> PrepareRoutingAsync(TaskItem task, RoutingValidation validation, CancellationToken cancellationToken);
}

/// <summary>The people asked to review or decide, the teams whose Guests may not and the reason such a Guest is refused with.</summary>
internal readonly record struct AskedPeople(IReadOnlyCollection<long> PersonIds, long[] TeamIds, Refusal GuestRefusal)
{
    /// <summary>Those with <paramref name="personIds" />, asked about <paramref name="task" />, which needs its project loaded.</summary>
    public static AskedPeople On(TaskItem task, IReadOnlyCollection<long> personIds) => new(personIds, [task.Project.TeamId, task.AssigningTeamId], Refusal.GuestCannotReview);
}

/// <summary>The person asking for a review, and those they may name.</summary>
internal readonly record struct ReviewAsking(long AuthorId, IReadOnlyList<PersonSummary> Candidates);

internal readonly record struct TeamRoutingTarget(long TeamId, long AuthorId, IReadOnlyCollection<long> ExcludedIds);

internal readonly record struct HandTarget(long PersonId, long? RoutedTeamId, long AuthorId, IReadOnlyCollection<long> ExcludedIds);

internal readonly record struct RoutingValidation(long TeamId, long AuthorId, long TargetId, IReadOnlyCollection<long> ExcludedIds);
