using Hasana.Application.Refusals;
using Hasana.Application.Selections;

namespace Hasana.Infrastructure.Selections;

/// <summary>What deleting a Selection takes.</summary>
/// <param name="CoveredIds">The ids of the tasks below another task of the Selection, which go with that one.</param>
/// <param name="DeletableIds">The ids of the tasks the caller may delete.</param> <param name="SubtaskCount">How many subtasks at any depth go too, without those of the Selection itself, those the caller may not read included.</param>
internal sealed record SelectedRemoval(IReadOnlySet<long> CoveredIds, IReadOnlySet<long> DeletableIds, int SubtaskCount)
{
    /// <summary>The tasks of <paramref name="tasks" /> that cannot be deleted.</summary>
    public IReadOnlyList<BlockingTask> BlockingOf(SelectedTasks tasks) =>
        tasks.BlockingBy(task => CoveredIds.Contains(task.Id) || DeletableIds.Contains(task.Id) ? null : Refusal.TaskDeleteNotAllowed);
}
