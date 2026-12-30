using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What setting the status of a task did, for its <see cref="StatusChangeResult" />.</summary>
/// <param name="Before">The status the task had.</param> <param name="After">The status it was given.</param>
public readonly record struct StatusChangeReadout(WorkStatus Before, WorkStatus After)
{
    /// <summary>The record that lets the change be undone; null when it offers no Undo.</summary>
    public StatusChange? Record { get; init; }

    /// <summary>The next copy the change made; null for none.</summary>
    public NextCopy? NextCopy { get; init; }

    /// <summary>How many subtasks at any depth a completed task left open.</summary>
    public int OpenSubtaskCount { get; init; }
}
