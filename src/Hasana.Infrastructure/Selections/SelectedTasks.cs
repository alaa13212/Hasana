using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Selections;

/// <summary>The tasks of a Selection as they stand for the caller.</summary>
/// <param name="Ids">The ids of the tasks, each once, in the order they were named.</param>
/// <param name="Readable">Those the caller may read, by id, with their projects.</param> <param name="ChangeableIds">The ids of those the caller may change.</param>
internal sealed record SelectedTasks(IReadOnlyList<long> Ids, IReadOnlyDictionary<long, TaskItem> Readable, IReadOnlySet<long> ChangeableIds)
{
    /// <summary>The tasks in the way of a change that refuses each task the caller may read for what <paramref name="refusalOf" /> answers, and any other as unknown.</summary>
    public IReadOnlyList<BlockingTask> BlockingBy(Func<TaskItem, Refusal?> refusalOf)
    {
        List<BlockingTask> blocking = [];
        foreach (long id in Ids)
        {
            Refusal? refusal = Readable.TryGetValue(id, out TaskItem? task) ? refusalOf(task) : Refusal.UnknownTask;
            if (refusal is { } reason)
                blocking.Add(new BlockingTask(id, task?.Name, reason));
        }

        return blocking;
    }

    /// <summary>As <see cref="BlockingBy" />, passing over a task <paramref name="isLeft" /> as it is and refusing one the caller may not change.</summary>
    public IReadOnlyList<BlockingTask> BlockingChange(Func<TaskItem, bool> isLeft, Func<TaskItem, Refusal?> refusalOf) =>
        BlockingBy(task => isLeft(task) ? null : ChangeableIds.Contains(task.Id) ? refusalOf(task) : Refusal.ProjectChangeNotAllowed);
}
