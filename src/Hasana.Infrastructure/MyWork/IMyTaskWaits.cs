using Hasana.Application.MyWork;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.MyWork;

/// <summary>Finds whom and what tasks wait on.</summary>
internal interface IMyTaskWaits
{
    /// <summary>
    ///     By task, the reviewers, deciders and unrouted teams each of <paramref name="taskIds" /> waits on, then a Requester with a question to answer, then the open
    ///     tasks holding it by finish to start, those <paramref name="scope" /> does not read without a name.
    /// </summary>
    Task<ILookup<long, WaitedOn>> ReadAsync(ReadScope scope, IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);
}
