// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Agents;

/// <summary>
///     The tasks related to a task, open ones with a Due date first and completed ones last; <c>CompletedCount</c> of <c>ReadableCount</c> are completed, counting
///     only tasks the agent's person may read.
/// </summary>
public sealed record AgentRelatedTasks(int CompletedCount, int ReadableCount, IReadOnlyList<AgentRelatedTask> Items)
{
    /// <summary>The related tasks as <paramref name="view" /> lists them.</summary>
    public static AgentRelatedTasks From(RelatedTasksView view) =>
        new(view.CompletedCount, view.ReadableCount, view.Items.Select(item => new AgentRelatedTask(item.LinkId, item.Id, item.Name, item.IsPrivate, item.Status, item.DueDate)).ToList());
}

/// <summary>A related task with its link id, task id, name, status and Due date; a task the person may not read is <c>IsPrivate</c> and has no task id, name, status or date.</summary>
public sealed record AgentRelatedTask(long LinkId, long? Id, string? Name, bool IsPrivate, WorkStatus? Status = null, DateOnly? DueDate = null);
