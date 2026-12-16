using Hasana.Domain.GitHub;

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
    IReadOnlyList<string> RequestedNames);
