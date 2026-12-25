using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Selections;

/// <summary>The tasks of a Selection as they stand for the caller.</summary>
/// <param name="Ids">The ids of the tasks, each once, in the order they were named.</param>
/// <param name="Readable">Those the caller may read, by id, with their projects.</param> <param name="ChangeableIds">The ids of those the caller may change.</param>
internal sealed record SelectedTasks(IReadOnlyList<long> Ids, IReadOnlyDictionary<long, TaskItem> Readable, IReadOnlySet<long> ChangeableIds)
{
    /// <summary>The refusals that are of what was chosen for the Selection and not of a task in it.</summary>
    private static readonly HashSet<Refusal> OF_THE_CHOICE =
    [
        Refusal.UnknownTeam, Refusal.TeamRetired, Refusal.UnknownPerson, Refusal.UnknownProject, Refusal.UnknownSection, Refusal.NeighbourNotInSection, Refusal.UnknownField, Refusal.InvalidFieldValue,
        Refusal.FieldOptionRemoved,
    ];

    /// <summary><paramref name="taskIds" /> with each id once; refuses more than a Selection holds.</summary>
    public static long[] IdsOf(IReadOnlyList<long> taskIds)
    {
        long[] ids = taskIds.Distinct().ToArray();
        return ids.Length <= SelectionLimits.MAX_TASKS ? ids : throw new RefusedException(Refusal.TooManySelected);
    }

    /// <summary>Refuses with <see cref="Refusal.SelectionRefused" /> when some task is in the way.</summary>
    public static void RefuseWhenBlocked(IReadOnlyList<BlockingTask> blocking)
    {
        if (blocking.Count > 0)
            throw new SelectionRefusedException(blocking);
    }

    /// <summary>
    ///     Runs <paramref name="change" /> for each task in turn, passing over one <paramref name="isLeft" /> as it is, and then refuses with every task it was refused for,
    ///     which undoes the open change.
    /// </summary>
    public async Task ChangeEachAsync(Func<TaskItem, bool> isLeft, Func<TaskItem, Task> change)
    {
        List<BlockingTask> blocking = [];
        foreach (long id in Ids)
        {
            TaskItem? task = Readable.GetValueOrDefault(id);
            try
            {
                if (task is null)
                    throw new RefusedException(Refusal.UnknownTask);

                if (!isLeft(task))
                    await change(task);
            }
            catch (RefusedException refused) when (!OF_THE_CHOICE.Contains(refused.Reason))
            {
                blocking.Add(new BlockingTask(id, task?.Name, refused.Reason));
            }
        }

        RefuseWhenBlocked(blocking);
    }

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
