namespace Hasana.Infrastructure.Reviews;

/// <summary>
///     A queued look at open reviews and Decision requests: those that ask the person with <paramref name="PersonId" />, who was deactivated or reactivated, or were asked by them, and those the leads of
///     teams have the move on.
/// </summary>
internal sealed record RecheckReviews(long? PersonId = null)
{
    /// <summary>The teams given another lead or place in the tree, whose stalled tasks and those of the teams below are looked at.</summary>
    public long[] TeamIds { get; init; } = [];

    /// <summary>The tasks given another team or assignee that are looked at.</summary>
    public long[] TaskIds { get; init; } = [];
}
