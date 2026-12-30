using Hasana.Application.Tasks;

namespace Hasana.Application.Selections;

/// <summary>What setting the status of a Selection or declining it did, for its <see cref="SelectionStatusResult" />.</summary>
/// <param name="Changes">What it did to each task that changed, in the order they changed.</param>
public readonly record struct SelectionStatusReadout(IReadOnlyList<StatusChangeResult> Changes)
{
    /// <summary>Whether every changed task was closed before.</summary>
    public bool IsEachClosedBefore { get; init; }

    /// <summary>How many subtasks at any depth the completed tasks left open.</summary>
    public int OpenSubtaskCount { get; init; }
}
