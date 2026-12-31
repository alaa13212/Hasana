using Hasana.Application.Refusals;
using Hasana.Domain.GitHub;

namespace Hasana.Infrastructure.GitHub;

/// <summary>The pull requests that deliverables are, kept in step with GitHub.</summary>
internal interface IPullRequests
{
    /// <summary>The pull request each of <paramref name="urls" /> names, in their order, without asking GitHub; refuses an address of none on the connected GitHub.</summary>
    Task<IReadOnlyList<PullRequestLink>> RequireLinksAsync(IReadOnlyList<string> urls, CancellationToken cancellationToken);

    /// <summary>
    ///     The pull requests at <paramref name="addresses" /> as GitHub tells them now, counted as read by the person with
    ///     <paramref name="readerId" />. Refuses with <see cref="Refusal.TooManyPullRequestReads" />, and with
    ///     <see cref="Refusal.UnknownPullRequest" />, after as long a wait, for one that is missing and one Hasana may not read.
    /// </summary>
    Task<IReadOnlyDictionary<PullRequestAddress, PullRequestSnapshot>> ReadForLinkAsync(IReadOnlyCollection<PullRequestAddress> addresses, long readerId, CancellationToken cancellationToken);

    /// <summary>
    ///     What GitHub says now of a linked pull request, counted as read by the person with <paramref name="readerId" />; refuses with
    ///     <see cref="Refusal.TooManyPullRequestReads" />.
    /// </summary>
    Task<PullRequestRead> ReadAsync(PullRequest pull, long readerId, CancellationToken cancellationToken);

    /// <summary>A snapshot as this moment takes it over.</summary>
    Task<PullRequestReading> ReadingOfAsync(PullRequestSnapshot snapshot, CancellationToken cancellationToken);

    /// <summary>
    ///     Reads pull requests again and takes over what GitHub says, which changes a task and its review only while the task is open.
    ///     Gives the ids of those it was down for.
    /// </summary>
    Task<IReadOnlyList<long>> RefreshAsync(IReadOnlyCollection<long> pullRequestIds, CancellationToken cancellationToken);

    /// <summary>Queues a read of the pull requests of a task that <see cref="PullRequest.IS_FOLLOWED" /> tells of and that were last read over a minute ago.</summary>
    Task RequestRefreshAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>
    ///     Queues, from the decision of a change to the task, a read of <paramref name="pulls" />, all of that task: now, or a minute after
    ///     the last one asked for, unless one is still to come.
    /// </summary>
    Task RequestRefreshAfterChangeAsync(long taskId, IReadOnlyList<PullRequest> pulls, CancellationToken cancellationToken);
}
