namespace Hasana.Domain.Tasks;

/// <summary>What changing or accepting a task's Due date did, with the Start date it moved along.</summary>
public readonly record struct DueDateChange(DateOnly? From, DateOnly? To, bool DidPassRequested, bool ShouldTellRequester)
{
    /// <summary>The Start date before the Due date changed; null when the task had none.</summary>
    public DateOnly? StartFrom { get; init; }

    /// <summary>The Start date after the Due date changed; null when the task has none.</summary>
    public DateOnly? StartTo { get; init; }

    /// <summary>Whether the change moved or cleared the Start date.</summary>
    public bool DidMoveStart => StartFrom != StartTo;

    /// <summary>This change with the Start date <paramref name="start" /> says it moved.</summary>
    public DueDateChange WithStart((DateOnly? From, DateOnly? To) start) => this with { StartFrom = start.From, StartTo = start.To };
}
