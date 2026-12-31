using System.Text.Json.Serialization;
using Hasana.Domain.Extensions;
using Hasana.Domain.GitHub;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>A deliverable's pull request as everyone who reads the task sees it: <paramref name="OpenedBy" /> is a GitHub name, null once that account is deleted, and <paramref name="ClosedAt" /> when it was merged or closed, null while it is open.</summary>
/// <param name="IsDeciding">Whether GitHub decides the current round.</param>
/// <param name="ReviewState">Whether GitHub counts it as approved, sent back or waiting for a review, whatever the Review in Hasana comes to.</param>
public sealed record PullRequestView(
    string Url,
    string Repository,
    int Number,
    string Title,
    PullRequestState State,
    bool IsDraft,
    string? OpenedBy,
    DateTimeOffset OpenedAt,
    DateTimeOffset? ClosedAt,
    string SourceBranch,
    string TargetBranch,
    PullRequestSize Size,
    bool IsUnreadable,
    bool IsAwaitingMerge,
    bool IsDeciding,
    IReadOnlyList<string> RequestedNames,
    ReviewDecision ReviewState,
    IReadOnlyList<GitHubReviewView> Reviews,
    DateTimeOffset ReadAt)
{
    /// <summary>Its repository and number, as GitHub writes them.</summary>
    [JsonIgnore]
    public string Reference => $"{Repository}#{Number.ToInvariantString()}";

    /// <summary>The pull request a deliverable is, which it must be.</summary>
    public static PullRequestView From(Deliverable deliverable)
    {
        PullRequest pull = deliverable.PullRequest!;
        return new PullRequestView(pull.Url, $"{pull.Owner}/{pull.Repository}", pull.Number, pull.Title, pull.State, pull.IsDraft,
            pull.OpenedBy, pull.OpenedAt, pull.ClosedAt, pull.SourceBranch, pull.TargetBranch, new PullRequestSize(pull.Additions, pull.Deletions, pull.ChangedFiles), pull.IsUnreadable,
            pull.IsAwaitingMerge && deliverable.IsMirrored, deliverable.IsMirrored && !deliverable.IsOver, pull.RequestedNames, pull.ReviewState, pull.StandingReviews.Select(GitHubReviewView.From).ToList(), pull.ReadAt);
    }
}
