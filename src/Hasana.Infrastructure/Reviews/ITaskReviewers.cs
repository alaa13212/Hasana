using Hasana.Application.People;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Says who may give a verdict or a decision on a task.</summary>
internal interface ITaskReviewers
{
    /// <summary>The active people who may review or decide on <paramref name="task" />, which needs its project loaded, by name.</summary>
    Task<IReadOnlyList<PersonSummary>> ReadEligibleAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>What keeps <paramref name="personId" /> out of those <see cref="ReadEligibleAsync" /> gives for <paramref name="task" />, which needs its project loaded; null when they are among them.</summary>
    Task<ReviewerBar?> FindBarAsync(TaskItem task, long personId, CancellationToken cancellationToken);

    /// <summary>The eligible people <paramref name="authorId" /> may name directly on <paramref name="task" /> without routing through a team.</summary>
    Task<IReadOnlyList<PersonSummary>> ReadDirectCandidatesAsync(TaskItem task, long authorId, CancellationToken cancellationToken);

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

/// <summary>The person asking for a review, and those they may name.</summary>
internal readonly record struct ReviewAsking(long AuthorId, IReadOnlyList<PersonSummary> Candidates);

internal readonly record struct TeamRoutingTarget(long TeamId, long AuthorId, IReadOnlyCollection<long> ExcludedIds);

internal readonly record struct HandTarget(long PersonId, long? RoutedTeamId, long AuthorId, IReadOnlyCollection<long> ExcludedIds);

internal readonly record struct RoutingValidation(long TeamId, long AuthorId, long TargetId, IReadOnlyCollection<long> ExcludedIds);
