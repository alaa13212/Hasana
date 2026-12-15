namespace Hasana.Infrastructure.Tasks;

/// <summary>Which project owns a task.</summary>
internal interface ITaskOwnership
{
    /// <summary>
    ///     Makes the project that takes over the owner of the tasks and of their subtasks at any depth, deleted ones too, within an open change;
    ///     what went with the project they leave goes with the one that takes over.
    /// </summary>
    Task HandOverAsync(HandOver handOver, CancellationToken cancellationToken);

    /// <summary>Hands each task that another project lists over to the lowest-numbered such project, within an open change; the ids of the tasks handed over.</summary>
    Task<IReadOnlyList<long>> PassOnAsync(PassOn passOn, CancellationToken cancellationToken);
}
