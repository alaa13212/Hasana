using Hasana.Application.Inbox;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Tasks;

namespace Hasana.Server.Apis.Tests;

/// <summary>What an assignee is told when their task is due and when it turns late.</summary>
public sealed class DueTaskReminderTests(PostgresContainer postgres) : InboxNewsTestsBase(postgres)
{
    [Fact]
    public async Task A_task_due_today_gets_one_item_that_turns_late_once_and_is_not_repeated()
    {
        await GiveAsync(due: 10);
        await RemindAsync();
        Assert.Empty(await RemindersAsync());

        GoTo(10);
        await RemindAsync();
        await RemindAsync();
        InboxItemView due = Assert.Single(await RemindersAsync());
        Assert.Equal((NoticeKind.TaskDue, true, false), (due.Kind, due.IsNew, due.Standing.IsSettled));
        Assert.Equal(["Sketch the hero is due today"], await WordsAsync(Cast.Mona, NoticeKind.TaskDue));
        await InboxOf(Cast.Mona).MarkSeenAsync(due.Id, Ct);

        GoTo(11);
        await RemindAsync();
        InboxItemView late = Assert.Single(await RemindersAsync());
        Assert.Equal((NoticeKind.TaskLate, true), (late.Kind, late.IsNew));
        Assert.Equal(["Sketch the hero is late"], await WordsAsync(Cast.Mona, NoticeKind.TaskLate));
        await InboxOf(Cast.Mona).MarkSeenAsync(late.Id, Ct);

        GoTo(12);
        await RemindAsync();
        Assert.False(Assert.Single(await RemindersAsync()).IsNew);
    }

    [Fact]
    public async Task The_item_settles_when_the_task_closes()
    {
        await GiveAsync(due: 8);
        await RemindAsync();

        await StatusAsync(Cast.Mona, WorkStatus.Done);

        Assert.True(Assert.Single(await RemindersAsync()).Standing.IsSettled);
    }

    [Fact]
    public async Task The_item_settles_when_the_Due_date_moves_on_and_the_new_day_is_told_again()
    {
        await GiveAsync(due: 8);
        await RemindAsync();

        await Cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(Asked, Day(14)), Ct);
        InboxItemView moved = Assert.Single(await RemindersAsync());
        Assert.Equal((false, true), (moved.IsNew, moved.Standing.IsSettled));

        GoTo(14);
        await RemindAsync();
        InboxItemView again = Assert.Single(await RemindersAsync());
        Assert.Equal((NoticeKind.TaskDue, true, false), (again.Kind, again.IsNew, again.Standing.IsSettled));
    }

    [Fact]
    public async Task Word_of_a_late_task_settles_when_the_Due_date_moves_ahead()
    {
        await GiveAsync(due: 10);
        GoTo(13);
        await RemindAsync();
        Assert.True(Assert.Single(await RemindersAsync()).IsNew);

        await Cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(Asked, Day(14)), Ct);

        InboxItemView late = Assert.Single(await RemindersAsync());
        Assert.Equal((NoticeKind.TaskLate, false, true), (late.Kind, late.IsNew, late.Standing.IsSettled));
    }

    [Fact]
    public async Task A_task_that_waits_on_its_reviewers_brings_no_reminder_until_its_date_runs_again()
    {
        await GiveAsync(due: 10);
        await Cast.Mona.RequestApprovalAsync(Asked, Cast.Sara);

        GoTo(10);
        await RemindAsync();
        GoTo(13);
        await RemindAsync();
        Assert.Empty(await RemindersAsync());

        await VerdictAsync(Cast.Sara, (Verdict.RequestChanges, "Darker"));
        GoTo((await Cast.Mona.Tasks.GetTaskAsync(Asked, Ct)).DueDate!.Value.Day);
        await RemindAsync();
        Assert.Equal(NoticeKind.TaskDue, Assert.Single(await RemindersAsync()).Kind);
    }

    [Fact]
    public async Task Whoever_gets_a_task_that_is_already_late_is_not_told_so()
    {
        await GiveAsync(due: 8);
        await RemindAsync();
        GoTo(9);
        await Cast.Lina.AssignAsync(Asked, Cast.Sara.Id);

        await RemindAsync();

        Assert.DoesNotContain(NoticeKind.TaskLate, await KindsAsync(Cast.Sara));
        Assert.DoesNotContain(NoticeKind.TaskLate, await KindsAsync(Cast.Mona));
    }

    [Fact]
    public async Task A_task_told_as_due_turns_late_when_its_Due_date_moves_back()
    {
        await GiveAsync(due: 10);
        GoTo(10);
        await RemindAsync();

        await Cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(Asked, Day(9)), Ct);
        await RemindAsync();

        Assert.Equal(NoticeKind.TaskLate, Assert.Single(await RemindersAsync()).Kind);
    }

    [Fact]
    public async Task An_assignee_no_check_reached_on_the_due_day_is_told_once_that_the_task_is_late()
    {
        await GiveAsync(due: 10);

        GoTo(13);
        await RemindAsync();
        InboxItemView late = Assert.Single(await RemindersAsync());
        Assert.Equal(NoticeKind.TaskLate, late.Kind);
        await InboxOf(Cast.Mona).MarkSeenAsync(late.Id, Ct);

        await RemindAsync();
        Assert.False(Assert.Single(await RemindersAsync()).IsNew);
    }

    [Fact]
    public async Task A_late_task_whose_Due_date_moves_to_another_passed_day_is_not_told_again_and_one_moved_ahead_is()
    {
        await GiveAsync(due: 10);
        GoTo(13);
        await RemindAsync();
        await InboxOf(Cast.Mona).MarkSeenAsync(Assert.Single(await RemindersAsync()).Id, Ct);

        await Cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(Asked, Day(11)), Ct);
        await RemindAsync();
        Assert.False(Assert.Single(await RemindersAsync()).IsNew);

        await Cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(Asked, Day(14)), Ct);
        await RemindAsync();
        GoTo(15);
        await RemindAsync();
        InboxItemView late = Assert.Single(await RemindersAsync());
        Assert.Equal((NoticeKind.TaskLate, true), (late.Kind, late.IsNew));
    }

    [Fact]
    public async Task Whoever_gets_a_late_task_no_check_reached_before_is_not_told_so()
    {
        await GiveAsync(due: 10);
        GoTo(11);
        await Cast.Lina.AssignAsync(Asked, Cast.Sara.Id);

        await RemindAsync();

        Assert.DoesNotContain(NoticeKind.TaskLate, await KindsAsync(Cast.Sara));
    }

    [Fact]
    public async Task A_Milestone_brings_no_reminder()
    {
        await GiveAsync(due: 8);
        await Cast.Mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = Asked, IsMilestone = true }, Ct);

        await RemindAsync();

        Assert.Empty(await RemindersAsync());
    }

    private Task GiveAsync(int due) => Cast.Lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = Asked, PersonId = Cast.Mona.Id, DueDate = Day(due) }, Ct);

    private Task RemindAsync() => Cast.Workspace.Server.RunCheckAsync<DueTaskWorker>();

    /// <summary>What Mona's queue of assigned work says of the task's Due date.</summary>
    private async Task<IReadOnlyList<InboxItemView>> RemindersAsync() =>
        (await InboxOf(Cast.Mona).GetItemsAsync(InboxQueue.AssignedToMe, Ct)).Where(item => item.Kind is NoticeKind.TaskDue or NoticeKind.TaskLate).ToList();
}
