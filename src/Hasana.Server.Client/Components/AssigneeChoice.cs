using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>A person to assign, with the team they are named in when it is not the task's.</summary>
public readonly record struct AssigneeChoice(long PersonId, long? TeamId = null)
{
    /// <summary>The form that assigns them the task with <paramref name="taskId" />, its notices held while it can be undone.</summary>
    public AssignTaskForm FormFor(long taskId) => new() { TaskId = taskId, PersonId = PersonId, TeamId = TeamId, IsNoticeHeld = true };
}
