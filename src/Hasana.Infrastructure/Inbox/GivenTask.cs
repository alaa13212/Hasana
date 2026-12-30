using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Inbox;

/// <summary>
///     A task that goes to <paramref name="To" />. <paramref name="FromPersonId" /> is null when nobody had it, or who had it has it again;
///     <paramref name="FromIntakeTeamId" />, of the team whose Intake it leaves, is null when it waited in none.
/// </summary>
internal readonly record struct GivenTask(TaskItem Task, AssignmentPlacement To, long? FromPersonId, long? FromIntakeTeamId)
{
    /// <summary>The id of the first activity entry of the change that gave it; null while that change is not saved.</summary>
    public long? FirstEntryId { get; private init; }

    /// <summary>What giving <paramref name="task" />, as it stands now, to <paramref name="to" /> does.</summary>
    public static GivenTask Of(TaskItem task, AssignmentPlacement to) => new(task, to, task.AssigneeId, task.IsInIntake ? task.AssigneeTeamId : null);

    /// <summary>What the saved <paramref name="change" /> to <paramref name="task" /> did; null when it gave the task to no person or team.</summary>
    public static GivenTask? Of(TaskItem task, AssignmentChange change)
    {
        if (change.AssigneeTeamIdAfter is not { } teamId)
            return null;

        long? fromPersonId = change.AssigneeIdBefore == task.AssigneeId ? null : change.AssigneeIdBefore;
        long? fromIntakeTeamId = change.IntakeEnteredAtBefore is null ? null : change.AssigneeTeamIdBefore;
        return new GivenTask(task, new AssignmentPlacement(teamId, change.AssigneeIdAfter), fromPersonId, fromIntakeTeamId) { FirstEntryId = change.ActivityIds.Select(id => (long?)id).Min() };
    }
}
