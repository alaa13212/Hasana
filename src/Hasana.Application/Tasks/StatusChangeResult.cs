using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What starting, stopping, completing, reopening, declining or merging a task offers: the token that undoes it, if it can be undone, and what it left or made.</summary>
public sealed record StatusChangeResult
{
    /// <summary>The result of a change that offers no Undo and made no next copy.</summary>
    public static readonly StatusChangeResult NONE = new();

    /// <summary>What undoes the change until <see cref="UndoExpiresAt" />; null when it offers no Undo.</summary>
    public Guid? UndoToken { get; init; }

    /// <summary>When <see cref="UndoToken" /> stops working; null when the change offers no Undo.</summary>
    public DateTimeOffset? UndoExpiresAt { get; init; }

    /// <summary>The status the change gave the task; null when it offers no Undo and made no next copy.</summary>
    public WorkStatus? Status { get; init; }

    /// <summary>The status the task had before the change; null when it offers no Undo and made no next copy.</summary>
    public WorkStatus? StatusBefore { get; init; }

    /// <summary>The next copy the change made; null for none.</summary>
    public NextCopy? NextCopy { get; init; }

    /// <summary>How many subtasks at any depth, those the caller may not read included, a completed task left open; none for one of a Selection.</summary>
    public int OpenSubtaskCount { get; init; }

    /// <summary>What moving a task from <paramref name="before" /> to <paramref name="status" /> is expected to give, before the server says what undoes it.</summary>
    public static StatusChangeResult Expected(WorkStatus status, WorkStatus? before) => new() { Status = status, StatusBefore = before };

    /// <summary>What the change <paramref name="readout" /> tells of offers, once its record notes how it left the task.</summary>
    public static StatusChangeResult From(StatusChangeReadout readout) => readout is { Record: null, NextCopy: null }
        ? NONE
        : new StatusChangeResult
        {
            UndoToken = readout.Record?.Token,
            UndoExpiresAt = readout.Record?.ExpiresAt,
            Status = readout.After,
            StatusBefore = readout.Before,
            NextCopy = readout.NextCopy,
            OpenSubtaskCount = readout.OpenSubtaskCount,
        };
}
