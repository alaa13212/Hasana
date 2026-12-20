namespace Hasana.Infrastructure.Tasks;

/// <summary>Which project owns a task.</summary>
internal interface ITaskOwnership
{
    /// <summary>
    ///     Makes the project that takes over the owner of the tasks and of their subtasks at any depth, deleted ones too, within an open change;
    ///     what went with the project they leave goes with the one that takes over. A Milestone that a project other than a Delivery project takes over stops
    ///     being one, recorded in its history and in that project's activity.
    /// </summary>
    Task HandOverAsync(HandOver handOver, CancellationToken cancellationToken);

    /// <summary>
    ///     Hands each task that another project lists over to the lowest-numbered such project, a Milestone to a Delivery one if any lists it, within an open
    ///     change, as <see cref="HandOverAsync" /> does. Answers the ids of the tasks handed over.
    /// </summary>
    Task<IReadOnlyList<long>> PassOnAsync(PassOn passOn, CancellationToken cancellationToken);
}
