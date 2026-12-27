using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What completing, reopening, declining or merging a task offers: the token that undoes it, if it can be undone.</summary>
public sealed record StatusChangeResult
{
    /// <summary>The result of a change that offers no Undo.</summary>
    public static readonly StatusChangeResult NONE = new();

    /// <summary>What undoes the change until <see cref="UndoExpiresAt" />; null when it offers no Undo.</summary>
    public Guid? UndoToken { get; init; }

    /// <summary>When <see cref="UndoToken" /> stops working; null when the change offers no Undo.</summary>
    public DateTimeOffset? UndoExpiresAt { get; init; }

    /// <summary>The status the change gave the task; null when it offers no Undo.</summary>
    public WorkStatus? Status { get; init; }

    /// <summary>What moving a task to <paramref name="status" /> is expected to give, before the server says what undoes it.</summary>
    public static StatusChangeResult Expected(WorkStatus status) => new() { Status = status };

    /// <summary>What undoes <paramref name="change" />, once it is noted how it left the task.</summary>
    public static StatusChangeResult From(StatusChange change) => new() { UndoToken = change.Token, UndoExpiresAt = change.ExpiresAt, Status = change.StatusAfter };
}
