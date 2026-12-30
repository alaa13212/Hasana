using Hasana.Application.Refusals;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Dependencies;

/// <summary>What the dependencies of all tasks together allow, and what becomes of them when tasks go.</summary>
internal interface IDependencyLinks
{
    /// <summary>Why a dependency of <paramref name="blockedTaskId" /> on <paramref name="blockingTaskId" />, which the two do not have yet, may not be added; within an open change, which it holds apart from the others that add dependencies.</summary>
    Task<DependencyFault> CheckNewAsync(long blockingTaskId, long blockedTaskId, CancellationToken cancellationToken);

    /// <summary>What there is room for among <paramref name="candidates" />, in the same queries however many there are; within an open change, which it holds as <see cref="CheckNewAsync" /> does.</summary>
    Task<DependencyRoom> ReadRoomAsync(IReadOnlyCollection<Dependency> candidates, CancellationToken cancellationToken);

    /// <summary>
    ///     Tells the assignees of the open tasks that waited on <paramref name="closed" />, which has just closed, and brings back to them
    ///     those that wait on nothing any more, within an open change holding it. Notes the places moved on <paramref name="record" />, if any, which
    ///     holds the notices when it holds its own.
    /// </summary>
    Task ReleaseAsync(TaskItem closed, StatusChange? record, CancellationToken cancellationToken);

    /// <summary>Tells the assignees of the tasks <paramref name="released" /> hold a notice for that still are open and waited on the task of the change, once for each task, within an open change holding them.</summary>
    Task TellReleasedAsync(IReadOnlyList<StatusChange> released, CancellationToken cancellationToken);

    /// <summary>Takes the back mark off the open tasks that wait on <paramref name="reopened" /> again, noting it on <paramref name="record" />, if any, within an open change holding it.</summary>
    Task HoldAgainAsync(TaskItem reopened, StatusChange? record, CancellationToken cancellationToken);

    /// <summary>Removes every dependency of the tasks for good, within an open change holding them.</summary>
    Task RemoveOfAsync(long[] taskIds, CancellationToken cancellationToken);

    /// <summary>Gives the original of <paramref name="merge" /> the dependencies of the duplicate, noting both in it and dropping those that would link a task to itself, repeat one it has, make a circle or pass the limit, within an open change holding both.</summary>
    Task MoveAsync(MergeChange merge, CancellationToken cancellationToken);

    /// <summary>
    ///     Gives the duplicate of <paramref name="merge" /> the dependencies it had and takes those the original got away, within an open change holding every task involved;
    ///     refuses with <see cref="Refusal.UndoChangedSince" /> when one may not be made any more.
    /// </summary>
    Task MoveBackAsync(MergeChange merge, CancellationToken cancellationToken);
}
