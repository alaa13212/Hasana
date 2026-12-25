using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Intake;

namespace Hasana.Infrastructure.Selections;

/// <summary>What the caller may do to the tasks of a Selection besides changing their status, tags and followers.</summary>
/// <param name="Tasks">The tasks.</param> <param name="PersonId">The id of the caller; null for an Actor that is no person.</param> <param name="Intake">What they may do to those that wait in an Intake.</param>
internal sealed record SelectedRights(SelectedTasks Tasks, long? PersonId, IntakeRights Intake)
{
    private static readonly SelectionAction[] ACTIONS =
    [
        SelectionAction.Assign, SelectionAction.ChangeDates, SelectionAction.SetRequestedDate, SelectionAction.SetField, SelectionAction.AddToProject,
        SelectionAction.Forward, SelectionAction.Claim, SelectionAction.Decline, SelectionAction.ReturnToIntake, SelectionAction.HandOff,
    ];

    /// <summary>The ids of the teams whose tasks the caller assigns.</summary>
    public required IReadOnlySet<long> AssigningTeamIds { get; init; }

    /// <summary>The ids of the open tasks whose dates the caller may change.</summary>
    public required IReadOnlySet<long> DatedIds { get; init; }

    /// <summary>The ids of the tasks the caller may add to another project.</summary>
    public required IReadOnlySet<long> AddableIds { get; init; }

    /// <summary>The tasks in the way of <paramref name="action" />.</summary>
    public IReadOnlyList<BlockingTask> BlockingOf(SelectionAction action) => Tasks.BlockingBy(task => RefusalOf(task, action));

    /// <summary>The tasks in the way of each action these rights decide.</summary>
    public IEnumerable<KeyValuePair<SelectionAction, IReadOnlyList<BlockingTask>>> ListBlocking() => ACTIONS.Select(action => KeyValuePair.Create(action, BlockingOf(action)));

    /// <summary>Why <paramref name="task" /> refuses <paramref name="action" /> whatever is chosen for it; null when it does not.</summary>
    public Refusal? RefusalOf(TaskItem task, SelectionAction action) => action switch
    {
        SelectionAction.Assign => AssigningTeamIds.Contains(task.AssigningTeamId) ? null : Refusal.AssignmentNotAllowed,
        SelectionAction.ChangeDates => task.IsClosed ? Refusal.ClosedTaskDatesNotChanged : DatedIds.Contains(task.Id) ? null : Refusal.DueDateNotAllowed,
        SelectionAction.SetRequestedDate => task.IsClosed ? Refusal.ClosedTaskDatesNotChanged : MayChangeRequestedDate(task) ? null : Refusal.RequestedDateNotAllowed,
        SelectionAction.SetField => Tasks.ChangeableIds.Contains(task.Id) ? null : Refusal.ProjectChangeNotAllowed,
        SelectionAction.AddToProject => AddableIds.Contains(task.Id) ? null : Refusal.ProjectChangeNotAllowed,
        SelectionAction.Forward or SelectionAction.Decline => !task.IsInIntake ? Refusal.NotInIntake : Intake.TriagedIds.Contains(task.Id) ? null : Refusal.TriageNotAllowed,
        SelectionAction.Claim => !task.IsInIntake ? Refusal.NotInIntake : Intake.ClaimableIds.Contains(task.Id) ? null : Refusal.ClaimNotAllowed,
        SelectionAction.ReturnToIntake => RefusalToPassOn(task, Refusal.ClosedTaskNotReturned),
        SelectionAction.HandOff => RefusalToPassOn(task, Refusal.ClosedTaskNotHandedOff),
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, "These rights do not decide this action."),
    };

    private Refusal? RefusalToPassOn(TaskItem task, Refusal whenClosed) =>
        !AssignmentRule.MayPassOn(task.AssigneeId, PersonId) ? Refusal.NotTheAssignee : task.IsClosed ? whenClosed : null;

    private bool MayChangeRequestedDate(TaskItem task) => task.MayChangeRequestedDate(new TaskChanger(PersonId, Tasks.ChangeableIds.Contains(task.Id)));
}
