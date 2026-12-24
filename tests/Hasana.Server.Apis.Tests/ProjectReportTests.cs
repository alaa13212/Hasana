using Hasana.Application.Deletion;
using Hasana.Application.Intake;
using Hasana.Application.Refusals;
using Hasana.Application.Reports;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Organisations;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>What a project's Report counts. The clock starts on Tuesday 8 December 2026 at noon, and Friday and Saturday are outside the work week.</summary>
public sealed class ProjectReportTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtReviewersCast _cast = null!;
    private TestWorkspace.Member _omar = null!;
    private long _engineering;

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtReviewersCast.StartAsync(postgres);
        _engineering = await _cast.Workspace.CreateTeamAsync("Engineering");
        _omar = await _cast.Workspace.AddPersonToAsync("Omar Salem", (_engineering, TeamRole.Lead));
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task Cycle_time_runs_from_the_first_assignment_to_completion_without_the_days_outside_the_work_week()
    {
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch the hero");
        GoTo(9);
        await _cast.Mona.AssignAsync(task, _cast.Mona.Id);
        GoTo(10);
        await _cast.Mona.AssignAsync(task, _cast.Sara.Id);
        GoTo(14);
        await CompleteAsync(task);

        CycleFigures tasks = (await ReadAsync()).Tasks;

        Assert.Equal(new CycleFigures { Completed = 1, Typical = TimeSpan.FromDays(3), Longest = TimeSpan.FromDays(3), ReviewShare = 0 }, tasks);
    }

    [Fact]
    public async Task Cycle_time_starts_on_a_later_Start_date_or_at_In_progress_when_that_is_sooner()
    {
        long planned = await PlannedAsync();
        long begun = await PlannedAsync();
        long dropped = await PlannedAsync();
        GoTo(9);
        await StatusAsync(begun, WorkStatus.InProgress);
        await _cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(dropped, null), Ct);
        GoTo(14);

        Assert.Equal([TimeSpan.FromHours(36), TimeSpan.FromDays(3), TimeSpan.FromDays(4)], [await TimeOfAsync(planned), await TimeOfAsync(begun), await TimeOfAsync(dropped)]);
    }

    [Fact]
    public async Task Review_wait_is_the_time_the_Due_date_was_paused_and_part_of_Cycle_time()
    {
        long task = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Sketch the hero");
        GoTo(9);
        await _cast.Mona.RequestApprovalAsync(task, _cast.Sara);
        GoTo(13);
        await ApproveAsSaraAsync(task);

        ProjectReport report = await ReadAsync();

        Assert.Equal((TimeSpan.FromDays(3), 2), (report.Tasks.Typical, Math.Round(report.Tasks.ReviewShare!.Value * 3, 6)));
        Assert.Equal((1, 0, TimeSpan.FromDays(2)), (report.Reviews.Asked, report.Reviews.Late, report.Reviews.TypicalAnswer));
    }

    [Fact]
    public async Task Intake_wait_stands_beside_Cycle_time_also_when_the_task_is_handed_off()
    {
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch the hero");
        await _cast.Mona.AssignTeamAsync(task, _cast.ArtId);
        GoTo(9);
        await _cast.Lina.AssignAsync(task, _cast.Mona.Id);
        GoTo(10);
        await _cast.Mona.HandOffAsync(task, _engineering);
        GoTo(14);
        await _omar.AssignAsync(task, _omar.Id);
        GoTo(15);
        await CompleteAsync(task);

        CycleFigures tasks = (await ReadAsync()).Tasks;

        Assert.Equal((TimeSpan.FromDays(2), TimeSpan.FromDays(3)), (tasks.Typical, tasks.TypicalIntakeWait));
    }

    [Fact]
    public async Task A_person_who_takes_the_task_along_to_another_team_keeps_its_Cycle_time_running()
    {
        await using (HasanaDbContext db = _cast.Workspace.OpenDatabase())
        {
            db.TeamMemberships.Add(new TeamMembership { TeamId = _engineering, PersonId = _cast.Mona.Id, Role = TeamRole.Member });
            await db.SaveChangesAsync(Ct);
        }

        long task = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Sketch the hero");
        GoTo(9);
        await _cast.Mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, PersonId = _cast.Mona.Id, TeamId = _engineering }, Ct);
        GoTo(10);
        await CompleteAsync(task);

        CycleFigures tasks = (await ReadAsync()).Tasks;

        Assert.Equal((TimeSpan.FromDays(2), null), (tasks.Typical, tasks.TypicalIntakeWait));
    }

    [Fact]
    public async Task A_reopened_task_leaves_the_earlier_period_and_the_time_it_was_closed_is_left_out()
    {
        long task = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Sketch the hero");
        GoTo(9);
        await CompleteAsync(task);
        GoTo(14);
        Assert.Equal(1, (await ReadAsync(OnDay(9))).Tasks.Completed);

        await StatusAsync(task, WorkStatus.ToDo);
        Assert.Equal(0, (await ReadAsync()).Tasks.Completed);
        GoTo(15);
        await CompleteAsync(task);

        Assert.Equal(0, (await ReadAsync(OnDay(9))).Tasks.Completed);
        Assert.Equal((1, TimeSpan.FromDays(2)), await CountAndTimeAsync(OnDay(15)));
    }

    [Fact]
    public async Task A_Rejected_task_set_to_Done_counts_when_it_was_set_to_Done()
    {
        long task = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Sketch the hero");
        GoTo(9);
        await _cast.Mona.AssignTeamAsync(task, _cast.ArtId);
        await _cast.Workspace.Server.Api<IIntakeService>(_cast.Workspace.Server.CreateSessionBrowser(_cast.Lina.Id)).DeclineAsync(new DeclineForm { TaskId = task, Reason = "Not this season" }, Ct);
        GoTo(15);
        await CompleteAsync(task);

        Assert.Equal(0, (await ReadAsync(OnDay(9))).Tasks.Completed);
        Assert.Equal((1, TimeSpan.FromDays(1)), await CountAndTimeAsync(OnDay(15)));
    }

    [Fact]
    public async Task Milestones_and_Rejected_and_deleted_tasks_are_out_and_a_restored_one_is_back()
    {
        long milestone = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Launch");
        long rejected = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Old poster");
        long deleted = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Sketch the hero");
        await _cast.Mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = milestone, IsMilestone = true }, Ct);
        GoTo(9);
        await CompleteAsync(milestone);
        await _cast.Workspace.SetStatusDirectlyAsync(rejected, WorkStatus.Rejected);
        await CompleteAsync(deleted);
        IDeletionService deletion = _cast.Workspace.Server.Api<IDeletionService>(_cast.Workspace.Admin.Browser);
        await deletion.DeleteTaskAsync(deleted, Ct);

        ProjectReport without = await ReadAsync();
        await deletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = deleted }, Ct);

        Assert.Equal((0, 0), (without.Tasks.Completed, without.LeftOut));
        Assert.Equal(1, (await ReadAsync()).Tasks.Completed);
    }

    [Fact]
    public async Task A_subtask_counts_only_when_someone_else_than_the_parents_assignee_had_it_at_completion()
    {
        long parent = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Sketch the hero");
        long same = await SubtaskAsync(parent, _cast.Mona);
        long other = await SubtaskAsync(parent, _cast.Sara);
        await SubtaskAsync(parent, null);
        long unassigned = await SubtaskAsync(parent, null);
        GoTo(9);
        foreach (long task in new[] { same, other, unassigned })
            await CompleteAsync(task);

        GoTo(10);
        await _cast.Mona.AssignAsync(parent, _cast.Sara.Id);

        ProjectReport report = await ReadAsync();

        Assert.Equal((1, 0), (report.Tasks.Completed, report.LeftOut));
    }

    [Fact]
    public async Task A_subtask_of_a_parent_nobody_has_counts()
    {
        long parent = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch the hero");
        long subtask = await SubtaskAsync(parent, _cast.Mona);
        GoTo(9);
        await CompleteAsync(subtask);

        Assert.Equal((1, TimeSpan.FromDays(1)), await CountAndTimeAsync());
    }

    [Fact]
    public async Task Copies_a_Repeat_makes_count_from_the_moment_they_come_to_be_with_the_person()
    {
        long task = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Water the plants");
        await _cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(task, Day(20)), Ct);
        await _cast.Mona.Tasks.ChangeRepeatAsync(new RepeatForm { TaskId = task, Kind = RepeatKind.Weekly, Weekdays = [DayOfWeek.Sunday] }, Ct);
        GoTo(9);
        await CompleteAsync(task);
        long copy = await CopyOfAsync(task);
        GoTo(10);
        await _cast.Mona.AssignAsync(copy, _cast.Sara.Id);
        GoTo(14);
        await CompleteAsync(copy);

        ProjectReport report = await ReadAsync();

        Assert.Equal((2, TimeSpan.FromDays(3), 0), (report.Tasks.Completed, report.Tasks.Longest, report.LeftOut));
    }

    [Fact]
    public async Task Tasks_never_assigned_are_left_out_and_told_of()
    {
        await CompleteAsync(await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch the hero"));

        ProjectReport report = await ReadAsync();

        Assert.Equal((0, null, 1), (report.Tasks.Completed, report.Tasks.Typical, report.LeftOut));
    }

    [Fact]
    public async Task A_task_two_projects_list_counts_in_both_with_its_whole_time_and_its_subtasks()
    {
        long backlog = await _cast.Mona.CreateBacklogAsync("Ideas", _cast.ArtId);
        long task = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Sketch the hero");
        long subtask = await SubtaskAsync(task, _cast.Sara);
        GoTo(9);
        await _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = backlog }, Ct);
        GoTo(10);
        await CompleteAsync(task);
        await _cast.Workspace.ApproveAsync(subtask, (_cast.Mona, _cast.Huda));

        foreach (long project in new[] { _cast.ProjectId, backlog })
        {
            ProjectReport report = await ReadAsync(project: project);
            Assert.Equal((2, TimeSpan.FromDays(2), 1), (report.Tasks.Completed, report.Tasks.Typical, report.Reviews.Asked));
        }
    }

    [Fact]
    public async Task Whoever_may_not_read_the_project_is_refused_its_Report()
    {
        long secret = await _cast.Mona.CreateProjectAsync("Secret", (_cast.ArtId, ItemVisibility.Private));

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => ReadAsAsync(_omar, (secret, new ReportPeriodQuery())));
        Assert.Equal(0, (await ReadAsAsync(_omar, (_cast.ProjectId, new ReportPeriodQuery()))).Tasks.Completed);
    }

    [Fact]
    public async Task Dates_out_of_order_are_refused() =>
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidReportPeriod, () => ReadAsync(new ReportPeriodQuery { Period = ReportPeriod.OwnDates, From = Day(3), To = Day(2) }));

    [Fact]
    public async Task The_period_before_stands_beside_and_each_week_has_a_point()
    {
        long early = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Sketch the hero");
        long late = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Paint the hero");
        GoTo(9);
        await CompleteAsync(early);
        await _cast.Mona.RequestApprovalAsync(late, _cast.Sara);
        GoTo(14);
        await ApproveAsSaraAsync(late);

        ProjectReport report = await ReadAsync(new ReportPeriodQuery { Period = ReportPeriod.OwnDates, From = Day(8), To = Day(14) });
        ProjectReport after = await ReadAsync(new ReportPeriodQuery { Period = ReportPeriod.OwnDates, From = Day(13), To = Day(17) });

        Assert.Equal([(Day(8), Day(12), 1, 1), (Day(13), Day(14), 1, 0)], report.Points.Select(point => (point.Dates.From, point.Dates.To, point.Tasks.Completed, point.Reviews.Asked)));
        Assert.Equal((1, 1, 0, 1), (after.Tasks.Completed, after.TasksBefore.Completed, after.Reviews.Asked, after.ReviewsBefore.Asked));
    }

    [Fact]
    public async Task Changing_the_work_week_works_past_periods_out_again()
    {
        long task = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Sketch the hero");
        GoTo(14);
        await CompleteAsync(task);
        Assert.Equal((1, TimeSpan.FromDays(4)), await CountAndTimeAsync());

        await using (HasanaDbContext db = _cast.Workspace.OpenDatabase())
        {
            Organisation organisation = await db.Organisations.SingleAsync(Ct);
            organisation.WorkWeek = Enum.GetValues<DayOfWeek>();
            await db.SaveChangesAsync(Ct);
        }

        Assert.Equal((1, TimeSpan.FromDays(6)), await CountAndTimeAsync());
    }

    [Fact]
    public async Task A_project_with_more_tasks_than_are_read_at_once_counts_them_all()
    {
        const int count = 1203;
        await using (HasanaDbContext db = _cast.Workspace.OpenDatabase())
        {
            foreach (int hours in Enumerable.Range(1, count))
            {
                TaskItem task = new()
                {
                    ProjectId = _cast.ProjectId,
                    Name = "Sketch",
                    CreatedAt = HasanaServer.START.AddDays(-7),
                    Status = WorkStatus.Done,
                    ClosedAt = HasanaServer.START.AddDays(-7).AddMinutes(hours),
                    AssigneeId = _cast.Mona.Id,
                    AssigneeTeamId = _cast.ArtId,
                    Homes = [new TaskHome { ProjectId = _cast.ProjectId }],
                };
                db.Tasks.Add(task);
                db.TaskActivities.Add(new TaskActivity { Task = task, ActorId = _cast.Mona.Id, At = task.CreatedAt, Kind = ActivityKind.Assigned, TargetId = _cast.Mona.Id });
            }

            await db.SaveChangesAsync(Ct);
        }

        CycleFigures tasks = (await ReadAsync()).Tasks;

        Assert.Equal((count, 602, count), (tasks.Completed, Math.Round(tasks.Typical!.Value.TotalMinutes), Math.Round(tasks.Longest!.Value.TotalMinutes)));
        Assert.InRange(tasks.SlowestTenth!.Value.TotalMinutes, 1082, 1084);
    }

    [Fact]
    public async Task A_project_with_more_reviews_asked_than_are_read_at_once_counts_them_all()
    {
        const int count = 2003;
        long task = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Sketch the hero");
        await using (HasanaDbContext db = _cast.Workspace.OpenDatabase())
        {
            foreach (int minutes in Enumerable.Range(1, count))
            {
                DateTimeOffset answered = HasanaServer.START.AddMinutes(minutes - count);
                db.RoundAsks.Add(new RoundAsk
                {
                    TaskId = task,
                    PersonId = _cast.Sara.Id,
                    AskedAt = HasanaServer.START.AddMinutes(-count),
                    DueDate = Day(20),
                    EndedAt = answered,
                    AnsweredAt = answered,
                    Ending = AskEnding.Answered,
                });
            }

            await db.SaveChangesAsync(Ct);
        }

        ReviewFigures reviews = (await ReadAsync()).Reviews;

        Assert.Equal((count, 1002), (reviews.Asked, Math.Round(reviews.TypicalAnswer!.Value.TotalMinutes)));
    }

    private static DateOnly Day(int day) => new(2026, 12, day);

    private static ReportPeriodQuery OnDay(int day) => new() { Period = ReportPeriod.OwnDates, From = Day(day), To = Day(day) };

    private void GoTo(int day) => _cast.Workspace.Server.Clock.Advance(HasanaServer.START.AddDays(day - HasanaServer.START.Day) - _cast.Workspace.Server.Clock.GetUtcNow());

    private Task<ProjectReport> ReadAsync(ReportPeriodQuery? query = null, long? project = null) => ReadAsAsync(_cast.Mona, (project ?? _cast.ProjectId, query ?? new ReportPeriodQuery()));

    private Task<ProjectReport> ReadAsAsync(TestWorkspace.Member reader, (long ProjectId, ReportPeriodQuery Query) report) =>
        _cast.Workspace.Server.Api<IReportService>(_cast.Workspace.Server.CreateSessionBrowser(reader.Id)).GetProjectAsync(report.ProjectId, report.Query, Ct);

    private async Task<(int Completed, TimeSpan? Typical)> CountAndTimeAsync(ReportPeriodQuery? query = null)
    {
        CycleFigures tasks = (await ReadAsync(query)).Tasks;
        return (tasks.Completed, tasks.Typical);
    }

    /// <summary>The Cycle time of <paramref name="task" /> once completed now, as the only one completed.</summary>
    private async Task<TimeSpan> TimeOfAsync(long task)
    {
        await CompleteAsync(task);
        (int completed, TimeSpan? typical) = await CountAndTimeAsync();
        await StatusAsync(task, WorkStatus.ToDo);
        Assert.Equal(1, completed);
        return typical!.Value;
    }

    /// <summary>A task given to Mona on the 8th that is planned to start on the 13th.</summary>
    private async Task<long> PlannedAsync()
    {
        long task = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Sketch the hero");
        await _cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(task, Day(17)), Ct);
        await _cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(task, Day(13)), Ct);
        return task;
    }

    private async Task<long> SubtaskAsync(long parent, TestWorkspace.Member? assignee)
    {
        long task = await _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Ink it" }, Ct);
        if (assignee is not null)
            await _cast.Mona.AssignAsync(task, assignee.Id);

        return task;
    }

    private Task CompleteAsync(long task) => StatusAsync(task, WorkStatus.Done);

    private Task StatusAsync(long task, WorkStatus status) => _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = status }, Ct);

    private async Task ApproveAsSaraAsync(long task) => await _cast.Sara.Reviews.GiveVerdictAsync(
        new VerdictForm { TaskId = task, DeliverableId = await _cast.Mona.FirstDeliverableIdAsync(task), Round = 1, Verdict = Verdict.Approve }, Ct);

    private async Task<long> CopyOfAsync(long task)
    {
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        return await db.TaskActivities.Where(entry => entry.Kind == ActivityKind.CreatedByRepeat && entry.TargetId == task).Select(entry => entry.TaskId).SingleAsync(Ct);
    }
}
