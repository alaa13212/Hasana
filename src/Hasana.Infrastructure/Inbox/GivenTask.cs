using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Inbox;

/// <summary>A task that goes to <paramref name="To" />, from the person or out of the Intake of the team named; null for neither.</summary>
internal readonly record struct GivenTask(TaskItem Task, AssignmentPlacement To, long? FromPersonId, long? FromIntakeTeamId)
{
    /// <summary><paramref name="task" />, as it stands before it goes to <paramref name="to" />.</summary>
    public static GivenTask Of(TaskItem task, AssignmentPlacement to) => new(task, to, task.AssigneeId, task.IsInIntake ? task.AssigneeTeamId : null);

    /// <summary><paramref name="task" />, as <paramref name="change" /> gave it, from nobody when who had it has it again; null when it named nobody to give it to.</summary>
    public static GivenTask? Of(TaskItem task, AssignmentChange change) => change.AssigneeTeamIdAfter is { } teamId
        ? new GivenTask(task, new AssignmentPlacement(teamId, change.AssigneeIdAfter), change.AssigneeIdBefore == task.AssigneeId ? null : change.AssigneeIdBefore,
            change.IntakeEnteredAtBefore is null ? null : change.AssigneeTeamIdBefore)
        : null;
}
