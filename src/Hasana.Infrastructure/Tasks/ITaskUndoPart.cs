namespace Hasana.Infrastructure.Tasks;

/// <summary>One kind of task change that participates in the shared Undo lifecycle: undoing, sending held notices and expiring.</summary>
internal interface ITaskUndoPart
{
    /// <summary>The order in which this kind of change runs on Undo; lower values run first.</summary>
    TaskUndoOrder UndoOrder { get; }

    /// <summary>The maker, expiry and task ids of the changes of this kind under each of <paramref name="tokens" /> that has any, read in one query.</summary>
    Task<IReadOnlyList<UndoPartInfo>> FindAsync(Guid[] tokens, CancellationToken cancellationToken);

    /// <summary>Undoes every change of this kind under <paramref name="token" /> within an open change holding its tasks.</summary>
    Task UndoAsync(Guid token, CancellationToken cancellationToken);

    /// <summary>Sends any notices held by changes of this kind under <paramref name="tokens" /> within an open change holding their tasks.</summary>
    Task SendHeldAsync(Guid[] tokens, CancellationToken cancellationToken);

    /// <summary>Sends any held notices and removes expired records of this kind under <paramref name="token" /> within an open change holding its tasks.</summary>
    Task ExpireAsync(Guid token, CancellationToken cancellationToken);
}
