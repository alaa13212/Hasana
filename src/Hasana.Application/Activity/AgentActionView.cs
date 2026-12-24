using Hasana.Application.People;
using Hasana.Domain.Comments;

namespace Hasana.Application.Activity;

/// <summary>Something an agent of a person did to a task.</summary>
/// <param name="ProjectId">The project whose page shows the task to the caller, or null when no readable project page does.</param>
/// <param name="Change">The entry of the task's activity history, or null when the agent commented.</param>
public sealed record AgentActionView(long TaskId, string TaskName, long? ProjectId, ActorSummary Actor, DateTimeOffset At, ActivityView? Change = null)
{
    /// <summary>The comment an agent wrote on <paramref name="task" />, which needs its author loaded.</summary>
    public static AgentActionView From(AgentActionTask task, Comment comment) => new(task.Id, task.Name, task.ProjectId, ActorSummary.Of(comment.Author, comment.AuthorKind), comment.CreatedAt);

    /// <summary>The change <paramref name="change" /> an agent made to <paramref name="task" />.</summary>
    public static AgentActionView From(AgentActionTask task, ActivityView change) => new(task.Id, task.Name, task.ProjectId, change.Actor, change.At, change);
}
