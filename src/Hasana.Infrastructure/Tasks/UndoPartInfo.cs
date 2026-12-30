using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>The maker, expiry and affected tasks of one kind of undoable change under the shared <paramref name="Token" />.</summary>
internal sealed record UndoPartInfo(Guid Token, IReadOnlyList<long> TaskIds)
{
    public long ActorId { get; private init; }

    public DateTimeOffset ExpiresAt { get; private init; }

    /// <summary>What the change and the Rules it set off have in common; null when it was saved alone.</summary>
    public Guid? CauseId { get; private init; }

    /// <summary>What undoing <paramref name="change" /> alone takes.</summary>
    public static UndoPartInfo From(UndoableChangeBase change) => From(change, [change.TaskId]);

    /// <summary>What undoing <paramref name="change" /> takes, with all else under its token, which affects the tasks with <paramref name="taskIds" />.</summary>
    public static UndoPartInfo From(UndoableChangeBase change, IReadOnlyList<long> taskIds) => new(change.Token, taskIds)
    {
        ActorId = change.ActorId,
        ExpiresAt = change.ExpiresAt,
        CauseId = change.CauseId,
    };
}
