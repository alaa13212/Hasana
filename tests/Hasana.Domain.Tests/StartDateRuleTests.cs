using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Domain.Tests;

public sealed class StartDateRuleTests
{
    private static readonly DateOnly START = new(2026, 12, 20);
    private static readonly DateOnly DUE = new(2026, 12, 25);

    [Fact]
    public void A_task_may_carry_a_start_date_only_with_a_due_date_and_outside_Intake()
    {
        Assert.False(new TaskItem { Status = WorkStatus.ToDo }.CanHaveStartDate);
        Assert.True(new TaskItem { Status = WorkStatus.ToDo, DueDate = DUE }.CanHaveStartDate);
        Assert.False(new TaskItem { Status = WorkStatus.ToDo, DueDate = DUE, AssigneeTeamId = 1 }.CanHaveStartDate);
    }

    [Fact]
    public void Entering_Intake_drops_the_start_date()
    {
        TaskItem task = new() { DueDate = DUE, StartDate = DUE.AddDays(-2) };

        DateMove dropped = task.EnterIntake(DateTimeOffset.UnixEpoch);

        Assert.Null(task.StartDate);
        Assert.Equal(new DateMove(DUE.AddDays(-2), null), dropped);
    }

    [Fact]
    public void A_start_date_may_fall_on_the_due_date_but_not_after_it()
    {
        TaskItem task = new() { DueDate = DUE };

        Assert.Equal(StartDateFault.None, task.CheckStartDate(DUE, task.DueDate));
        Assert.Equal(StartDateFault.AfterDueDate, task.CheckStartDate(DUE.AddDays(1), task.DueDate));
    }

    [Fact]
    public void Clearing_the_due_date_clears_the_start_date_and_says_so()
    {
        TaskItem task = new() { DueDate = DUE, StartDate = START };

        DueDateChange change = task.ChangeDueDate(null);

        Assert.Null(task.StartDate);
        Assert.Equal(START, change.Start.From);
        Assert.Null(change.Start.To);
    }

    [Fact]
    public void A_due_date_moved_to_before_the_start_date_moves_the_start_date_back_by_the_same_days()
    {
        TaskItem task = new() { DueDate = DUE, StartDate = START, ManualPushCount = 0 };

        DueDateChange change = task.ChangeDueDate(DUE.AddDays(-7));

        Assert.Equal(START.AddDays(-7), task.StartDate);
        Assert.True(change.Start.IsMoved);
        Assert.Equal(0, task.ManualPushCount);
    }

    [Fact]
    public void A_due_date_moved_but_not_before_the_start_date_leaves_it_where_it_is()
    {
        TaskItem task = new() { DueDate = DUE, StartDate = START };

        Assert.False(task.ChangeDueDate(START).Start.IsMoved);
        Assert.False(task.ChangeDueDate(DUE.AddDays(10)).Start.IsMoved);
        Assert.Equal(START, task.StartDate);
    }

    [Fact]
    public void Extending_the_due_date_for_a_pause_leaves_the_start_date()
    {
        TaskItem task = new() { DueDate = DUE, StartDate = START };
        WorkingCalendar calendar = new(new CalendarSettings([DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday], "Asia/Riyadh"), new FakeTimeProvider());

        task.ExtendDueDate(3, calendar);

        Assert.Equal(START, task.StartDate);
        Assert.True(task.DueDate > DUE);
    }
}
