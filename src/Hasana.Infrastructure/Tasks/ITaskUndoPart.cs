namespace Hasana.Infrastructure.Tasks;

/// <summary>One kind of task change that participates in the shared Undo lifecycle: undoing, sending held notices and expiring.</summary>
internal interface ITaskUndoPart
{
    /// <summary>Lower order runs first on Undo, so assignments restore Intake and assignee rights before dates are checked.</summary>
    int UndoOrder { get; }

    /// <summary>The maker, expiry and task ids of any change of this kind under <paramref name="token" />; null when it has none.</summary>
    Task<UndoPartInfo?> FindAsync(Guid token, CancellationToken cancellationToken);

    /// <summary>Undoes every change of this kind under <paramref name="token" /> within an open change holding its tasks.</summary>
    Task UndoAsync(Guid token, CancellationToken cancellationToken);

    /// <summary>Sends any notices held by changes of this kind under <paramref name="token" /> within an open change holding its tasks.</summary>
    Task SendHeldAsync(Guid token, CancellationToken cancellationToken);

    /// <summary>Sends any held notices and removes expired records of this kind under <paramref name="token" /> within an open change holding its tasks.</summary>
    Task ExpireAsync(Guid token, CancellationToken cancellationToken);
}
