using Hasana.Domain.Reviews;

namespace Hasana.Domain.GitHub;

/// <summary>A pull request as one read told it: <paramref name="Decision" /> is null where the branch asks for no review, <paramref name="ClosedAt" /> is when it was merged or closed and null while it is open, <paramref name="AskedAt" /> is when GitHub was asked.</summary>
public sealed record PullRequestSnapshot(
    string Title,
    PullRequestState State,
    DateTimeOffset? ClosedAt,
    bool IsDraft,
    ReviewDecision? Decision,
    IReadOnlyList<SnapshotReview> Reviews,
    IReadOnlyList<string> RequestedNames,
    DateTimeOffset AskedAt);

/// <summary>One review on GitHub, given by <paramref name="Login" />, an app account when <paramref name="IsBot" />.</summary>
public sealed record SnapshotReview(string NodeId, string Login, bool IsBot, Verdict Kind, DateTimeOffset At);
