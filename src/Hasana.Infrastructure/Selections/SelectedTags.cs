using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;

namespace Hasana.Infrastructure.Selections;

/// <summary>The tags of a Selection.</summary>
/// <param name="Listed">The tags that a project of any of the tasks, which the caller may read, lists, by name.</param>
/// <param name="Offered">Which of them each task can take.</param> <param name="Worn">Which tags each task has.</param>
internal sealed record SelectedTags(IReadOnlyList<TagSummary> Listed, IReadOnlySet<TaggedTask> Offered, IReadOnlySet<TaggedTask> Worn)
{
    /// <summary>The tasks of <paramref name="tasks" /> without the tag that cannot take it.</summary>
    public IReadOnlyList<BlockingTask> BlockingAdd(SelectedTasks tasks, long tagId) =>
        tasks.BlockingChange(task => Has(task.Id, tagId), task => RefusalOf(task.Id, tagId));

    /// <summary>The tasks of <paramref name="tasks" /> with the tag that it cannot be taken off.</summary>
    public IReadOnlyList<BlockingTask> BlockingRemove(SelectedTasks tasks, long tagId) =>
        tasks.BlockingChange(task => !Has(task.Id, tagId), task => RefusalOf(task.Id, tagId));

    /// <summary>Whether the task has the tag.</summary>
    public bool Has(long taskId, long tagId) => Worn.Contains(new TaggedTask(taskId, tagId));

    private Refusal? RefusalOf(long taskId, long tagId) => Offered.Contains(new TaggedTask(taskId, tagId)) ? null : Refusal.TagNotOffered;
}
