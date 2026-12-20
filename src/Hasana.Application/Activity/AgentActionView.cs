using Hasana.Application.People;
using Hasana.Domain.Comments;

namespace Hasana.Application.Activity;

/// <summary>Something an agent of a person did to a task.</summary>
/// <param name="ProjectId">The project whose page shows the task to the caller, or null when no readable project page does.</param>
/// <param name="Change">The entry of the task's activity history, or null when the agent commented.</param>
public sealed record AgentActionView(long TaskId, string TaskName, long? ProjectId, PersonSummary Actor, DateTimeOffset At, ActivityView? Change = null)
{
    /// <summary>The comment an agent wrote, which needs its author loaded, before the task's name and project are added.</summary>
    public static AgentActionView From(Comment comment) => new(comment.TaskId, string.Empty, null, PersonSummary.Of(comment.Author, true), comment.CreatedAt);

    /// <summary>The change <paramref name="change" /> an agent made to the task <paramref name="taskId" />, before the task's name and project are added.</summary>
    public static AgentActionView From(long taskId, ActivityView change) => new(taskId, string.Empty, null, change.Actor, change.At, change);
}
