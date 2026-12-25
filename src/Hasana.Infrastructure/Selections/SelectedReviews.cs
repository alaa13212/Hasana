using Hasana.Application.Selections;
using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Selections;

/// <summary>The tasks of a Selection with how the reviews and Decision requests of those the caller may read stand, by task id.</summary>
internal sealed record SelectedReviews(SelectedTasks Tasks, IReadOnlyDictionary<long, TaskReviewState> States)
{
    /// <summary>The ids of the tasks the caller may read that do not have <paramref name="status" /> yet.</summary>
    public IEnumerable<long> IdsNotAt(WorkStatus status) => Tasks.Readable.Values.Where(task => !IsAt(task, status)).Select(task => task.Id);

    /// <summary>How many tasks the caller may read have <paramref name="status" /> already.</summary>
    public int CountAt(WorkStatus status) => Tasks.Readable.Values.Count(task => IsAt(task, status));

    /// <summary>The tasks that cannot be given <paramref name="status" />.</summary>
    public IReadOnlyList<BlockingTask> BlockingOf(WorkStatus status) =>
        Tasks.BlockingChange(task => IsAt(task, status), task => new ReviewedTask(task, States[task.Id]).CheckSelectedStatus(status)?.ToRefusal());

    /// <summary>Whether the task has the status already; an Approved one is as complete as a Done one.</summary>
    private static bool IsAt(TaskItem task, WorkStatus status) => status == WorkStatus.Done ? task.Status.IsReached() : task.Status == status;
}
