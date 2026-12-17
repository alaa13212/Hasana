using Hasana.Domain.GitHub;

namespace Hasana.Infrastructure.GitHub;

/// <summary>The pull requests that deliverables are, kept in step with GitHub.</summary>
internal interface IPullRequests
{
    /// <summary>The pull request at <paramref name="url" /> as GitHub tells it now; refuses when it cannot be linked.</summary>
    Task<LinkedPullRequest> ReadForLinkAsync(string url, CancellationToken cancellationToken);

    /// <summary>What GitHub says now of a linked pull request.</summary>
    Task<PullRequestRead> ReadAsync(PullRequest pull, CancellationToken cancellationToken);

    /// <summary>A snapshot as this moment takes it over.</summary>
    Task<PullRequestReading> ReadingOfAsync(PullRequestSnapshot snapshot, CancellationToken cancellationToken);

    /// <summary>Reads pull requests of open tasks again and takes over what GitHub says.</summary>
    Task RefreshAsync(IReadOnlyCollection<long> pullRequestIds, CancellationToken cancellationToken);

    /// <summary>Queues a read of the unmerged pull requests of a task that were last read over a minute ago.</summary>
    Task RequestRefreshAsync(long taskId, CancellationToken cancellationToken);
}
