using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Domain.Tests;

public sealed class DateRuleTests
{
    private static readonly DateOnly REQUESTED = new(2026, 12, 20);
    private static readonly DateOnly EARLIER = new(2026, 12, 18);
    private static readonly DateOnly LATER = new(2026, 12, 25);

    [Fact]
    public void Anyone_who_can_change_open_task_may_set_requested_date_when_there_is_no_requester()
    {
        TaskItem task = new() { Status = WorkStatus.ToDo, RequesterId = null };

        Assert.True(task.MayChangeRequestedDate(new TaskChanger(PersonId: 5, CanChangeTask: true)));
        Assert.False(task.MayChangeRequestedDate(new TaskChanger(PersonId: 5, CanChangeTask: false)));
    }

    [Fact]
    public void Only_the_requester_may_change_or_clear_requested_date_once_set()
    {
        TaskItem task = new() { Status = WorkStatus.ToDo, RequesterId = 1 };

        Assert.True(task.MayChangeRequestedDate(new TaskChanger(PersonId: 1, CanChangeTask: false)));
        Assert.False(task.MayChangeRequestedDate(new TaskChanger(PersonId: 2, CanChangeTask: true)));
    }

    [Fact]
    public void Closed_tasks_forbid_date_changes()
    {
        TaskItem task = new() { Status = WorkStatus.Done, RequesterId = 1, AssigneeId = 2 };

        Assert.False(task.MayChangeRequestedDate(new TaskChanger(PersonId: 1, CanChangeTask: true)));
        Assert.False(task.MayChangeDates(new TaskChanger(PersonId: 2, CanChangeTask: false), new TeamRights(TeamRole.Lead, TeamRight.Dispatch)));
    }

    [Fact]
    public void Assignee_lead_and_dispatcher_may_change_due_date_on_open_task()
    {
        TaskItem task = new() { Status = WorkStatus.InProgress, AssigneeId = 2 };

        Assert.True(task.MayChangeDates(new TaskChanger(PersonId: 2, CanChangeTask: false), TeamRights.NONE));
        Assert.True(task.MayChangeDates(new TaskChanger(PersonId: 3, CanChangeTask: false), new TeamRights(TeamRole.Lead, TeamRight.Dispatch)));
        Assert.True(task.MayChangeDates(new TaskChanger(PersonId: 4, CanChangeTask: false), new TeamRights(TeamRole.Dispatcher, TeamRight.Dispatch)));
        Assert.False(task.MayChangeDates(new TaskChanger(PersonId: 5, CanChangeTask: false), new TeamRights(TeamRole.Member, TeamRight.None)));
    }

    [Fact]
    public void A_Rule_changes_the_dates_of_tasks_of_its_own_team_only()
    {
        TaskItem task = new() { Status = WorkStatus.InProgress, AssigneeId = 2 };
        TaskItem milestone = new() { Status = WorkStatus.ToDo };
        TaskItem closed = new() { Status = WorkStatus.Done };
        TaskChanger rule = new(PersonId: null, CanChangeTask: true) { IsRule = true };
        TeamRights ownTeam = new(TeamRole.Member, TeamRight.None);
        milestone.MarkMilestone();

        Assert.True(task.MayChangeDates(rule, ownTeam));
        Assert.True(milestone.MayChangeDates(rule, ownTeam));
        Assert.False(task.MayChangeDates(rule, TeamRights.NONE));
        Assert.False(milestone.MayChangeDates(rule, TeamRights.NONE));
        Assert.False(closed.MayChangeDates(rule, ownTeam));
    }

    [Fact]
    public void An_Actor_that_is_no_person_is_not_taken_for_a_missing_Requester_or_assignee()
    {
        TaskItem unassigned = new() { Status = WorkStatus.ToDo };
        TaskChanger nobody = new(PersonId: null, CanChangeTask: false);

        Assert.False(unassigned.MayChangeDates(nobody, TeamRights.NONE));
        Assert.False(unassigned.MayChangeRequestedDate(nobody));
        Assert.False(unassigned.MayChangeRepeat(nobody));
        Assert.False(AssignmentRule.MayPassOn(unassigned.AssigneeId, personId: null));
    }

    [Fact]
    public void Accepting_sets_due_and_original_due_without_pushing_and_tells_requester_only_when_different()
    {
        TaskItem task = new() { RequesterId = 1, RequestedDate = REQUESTED };

        DueDateChange same = task.AcceptDueDate(REQUESTED);
        Assert.Equal(REQUESTED, task.DueDate);
        Assert.Equal(REQUESTED, task.OriginalDueDate);
        Assert.Equal(0, task.PushCount);
        Assert.False(same.ShouldTellRequester);
        Assert.False(same.DidPassRequested);

        TaskItem differed = new() { RequesterId = 1, RequestedDate = REQUESTED };
        DueDateChange pushed = differed.AcceptDueDate(LATER);
        Assert.Equal(LATER, differed.DueDate);
        Assert.Equal(LATER, differed.OriginalDueDate);
        Assert.Equal(0, differed.PushCount);
        Assert.True(pushed.ShouldTellRequester);
        Assert.True(pushed.DidPassRequested);
    }

    [Fact]
    public void Accepting_after_hand_off_keeps_first_original_due_date_and_does_not_increment_push_count()
    {
        TaskItem task = new()
        {
            RequesterId = 1,
            RequestedDate = REQUESTED,
            DueDate = EARLIER,
            OriginalDueDate = EARLIER,
            PushCount = 1,
        };

        DueDateChange change = task.AcceptDueDate(LATER);

        Assert.Equal(LATER, task.DueDate);
        Assert.Equal(EARLIER, task.OriginalDueDate);
        Assert.Equal(1, task.PushCount);
        Assert.True(change.ShouldTellRequester);
        Assert.True(change.DidPassRequested);
    }

    [Fact]
    public void Moving_due_date_later_increments_push_count_while_earlier_or_clearing_does_not()
    {
        TaskItem task = new() { RequesterId = 1, RequestedDate = REQUESTED };

        DueDateChange initial = task.ChangeDueDate(EARLIER);
        Assert.Equal(0, task.PushCount);
        Assert.Equal(EARLIER, task.OriginalDueDate);
        Assert.True(initial.ShouldTellRequester);
        Assert.False(initial.DidPassRequested);

        DueDateChange push = task.ChangeDueDate(LATER);
        Assert.Equal(1, task.PushCount);
        Assert.Equal(EARLIER, task.OriginalDueDate);
        Assert.True(push.ShouldTellRequester);
        Assert.True(push.DidPassRequested);

        DueDateChange earlier = task.ChangeDueDate(REQUESTED);
        Assert.Equal(1, task.PushCount);
        Assert.True(earlier.ShouldTellRequester);
        Assert.False(earlier.DidPassRequested);

        DueDateChange cleared = task.ChangeDueDate(null);
        Assert.Null(task.DueDate);
        Assert.Equal(1, task.PushCount);
        Assert.Equal(EARLIER, task.OriginalDueDate);
        Assert.True(cleared.ShouldTellRequester);
        Assert.False(cleared.DidPassRequested);
    }
}
