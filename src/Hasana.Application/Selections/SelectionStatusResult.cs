using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Selections;

/// <summary>What setting the status of a Selection or declining it changed, with the tokens that undo it.</summary>
/// <param name="ChangedCount">How many of the tasks had another status before.</param>
public sealed record SelectionStatusResult(int ChangedCount)
{
    /// <summary>The result of a change that every task had already.</summary>
    public static readonly SelectionStatusResult NONE = new(0);

    /// <summary>What undoes the change of each task that offers Undo, in the order they changed, for <see cref="ITaskUndoService.UndoEachAsync" />.</summary>
    public IReadOnlyList<Guid> UndoTokens { get; init; } = [];

    /// <summary>The status every changed task had before; null when they differed or one offers no Undo.</summary>
    public WorkStatus? StatusBefore { get; init; }

    /// <summary>How many subtasks at any depth, those the caller may not read included, the completed tasks left open.</summary>
    public int OpenSubtaskCount { get; init; }

    /// <summary>How many of the changed tasks offer no Undo.</summary>
    public int KeptCount => ChangedCount - UndoTokens.Count;

    /// <summary>What <paramref name="changes" />, one for each task that changed, did together, leaving <paramref name="openSubtaskCount" /> subtasks open.</summary>
    public static SelectionStatusResult From(IReadOnlyList<StatusChangeResult> changes, int openSubtaskCount)
    {
        List<WorkStatus?> before = changes.Select(change => change.StatusBefore).Distinct().ToList();
        return changes.Count == 0
            ? NONE
            : new SelectionStatusResult(changes.Count)
            {
                UndoTokens = changes.Select(change => change.UndoToken).OfType<Guid>().ToList(),
                StatusBefore = before.Count == 1 ? before[0] : null,
                OpenSubtaskCount = openSubtaskCount,
            };
    }
}
