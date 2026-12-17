using Hasana.Domain.GitHub;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>A deliverable's pull request as everyone who reads the task sees it.</summary>
/// <param name="IsDeciding">Whether GitHub decides the current round.</param>
/// <param name="RequestedNames">The GitHub names of the people and teams it waits on.</param>
public sealed record PullRequestView(
    string Url,
    string Repository,
    int Number,
    string Title,
    PullRequestState State,
    bool IsDraft,
    bool IsUnreadable,
    bool IsAwaitingMerge,
    bool IsDeciding,
    IReadOnlyList<string> RequestedNames)
{
    /// <summary>The pull request a deliverable is, which it must be.</summary>
    public static PullRequestView From(Deliverable deliverable)
    {
        PullRequest pull = deliverable.PullRequest!;
        return new PullRequestView(pull.Url, $"{pull.Owner}/{pull.Repository}", pull.Number, pull.Title, pull.State, pull.IsDraft, pull.IsUnreadable,
            pull.IsAwaitingMerge && deliverable.IsMirrored, deliverable.IsMirrored && !deliverable.IsOver, pull.RequestedNames);
    }
}
