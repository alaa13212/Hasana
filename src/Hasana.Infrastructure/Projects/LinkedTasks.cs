using Hasana.Application.Decisions;

namespace Hasana.Infrastructure.Projects;

/// <summary>The tasks Recorded decisions link, read for one reader: the task each stands for now, and how the reader sees that task.</summary>
/// <param name="Survivors">The task each linked id stands for: the task it merged into, or itself.</param>
/// <param name="Views">How the reader sees each task a linked id stands for.</param>
internal sealed record LinkedTasks(IReadOnlyDictionary<long, long> Survivors, IReadOnlyDictionary<long, RecordedDecisionTaskView> Views)
{
    /// <summary>The id of the task the linked <paramref name="taskId" /> stands for now.</summary>
    public long SurvivorOf(long taskId) => Survivors.GetValueOrDefault(taskId, taskId);

    /// <summary>How the reader sees the linked <paramref name="taskId" />.</summary>
    public RecordedDecisionTaskView ViewOf(long taskId) => Views.GetValueOrDefault(SurvivorOf(taskId)) ?? RecordedDecisionTaskView.Deleted;

    /// <summary>How the reader sees the linked <paramref name="taskIds" />, once each task they stand for, in id order.</summary>
    public IReadOnlyList<RecordedDecisionTaskView> Distinct(IEnumerable<long> taskIds) =>
        taskIds.Select(SurvivorOf).Distinct().Order().Select(ViewOf).ToList();
}
