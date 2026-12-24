using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Selections;

/// <summary>The tags of a Selection.</summary>
/// <param name="Listed">The tags that a project of any of the tasks, which the caller may read, lists, by name.</param>
/// <param name="Offered">Which of them each task can take.</param> <param name="Worn">Which of those it can take each task has, which are all the caller sees on it.</param>
internal sealed record SelectedTags(IReadOnlyList<TagSummary> Listed, IReadOnlySet<TaggedTask> Offered, IReadOnlySet<TaggedTask> Worn)
{
    /// <summary>The tasks of <paramref name="tasks" /> without the tag that cannot take it.</summary>
    public IReadOnlyList<BlockingTask> BlockingAdd(SelectedTasks tasks, long tagId) =>
        tasks.BlockingChange(task => Has(task.Id, tagId), task => Offered.Contains(new TaggedTask { TaskId = task.Id, TagId = tagId }) ? null : Refusal.TagNotOffered);

    /// <summary>The tasks of <paramref name="tasks" /> with the tag that it cannot be taken off.</summary>
    public IReadOnlyList<BlockingTask> BlockingRemove(SelectedTasks tasks, long tagId) =>
        tasks.BlockingChange(task => !Has(task.Id, tagId), _ => null);

    /// <summary>The listed tags as they stand on <paramref name="tasks" />.</summary>
    public IReadOnlyList<SelectionTag> StandingOn(SelectedTasks tasks) =>
        Listed.Select(tag => SelectionTag.From(tag, new SelectionTagReadout(tasks.Readable.Keys.Count(id => Has(id, tag.Id)), BlockingAdd(tasks, tag.Id), BlockingRemove(tasks, tag.Id)))).ToList();

    /// <summary>Whether the caller sees the tag on the task.</summary>
    public bool Has(long taskId, long tagId) => Worn.Contains(new TaggedTask { TaskId = taskId, TagId = tagId });
}
