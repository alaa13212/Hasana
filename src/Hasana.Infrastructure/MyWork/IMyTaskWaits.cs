using Hasana.Application.MyWork;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.MyWork;

/// <summary>Finds whom and what tasks wait on.</summary>
internal interface IMyTaskWaits
{
    /// <summary>
    ///     By task, the reviewers, deciders and unrouted teams each of <paramref name="taskIds" /> waits on, then a Requester with a question to answer, then the open
    ///     tasks holding it by finish to start by name, last and without a name one for all those <paramref name="scope" /> does not read.
    /// </summary>
    Task<ILookup<long, WaitedOn>> ReadAsync(ReadScope scope, IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);

    /// <summary>
    ///     By task, the moment the longest wait of each of <paramref name="taskIds" /> began: when the round still waited for was sent or asked, the Requester was
    ///     asked, or the latest of the blocking task being linked and either of the two last being reopened. A wait whose beginning was not recorded counts from when its tasks were added.
    /// </summary>
    Task<IReadOnlyDictionary<long, DateTimeOffset>> ReadSinceAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);
}
