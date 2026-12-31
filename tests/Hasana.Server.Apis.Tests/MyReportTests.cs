using System.Globalization;
using System.Net;
using Hasana.Application.Decisions;
using Hasana.Application.Deletion;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reports;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using ModelContextProtocol.Client;
using static Hasana.Server.Apis.Tests.AgentClientCalls;

namespace Hasana.Server.Apis.Tests;

public sealed class MyReportTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtReviewersCast _cast = null!;

    public async ValueTask InitializeAsync() => _cast = await ArtReviewersCast.StartAsync(postgres);

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task It_counts_what_was_asked_of_the_reader_how_much_was_late_and_how_long_answers_took()
    {
        long quick = await RequestedAsync(_cast.Sara);
        long slow = await RequestedAsync(_cast.Sara);
        await RequestedAsync(_cast.Sara);
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromHours(4));
        await AnswerAsync(_cast.Sara, quick);
        GoTo(13);
        await AnswerAsync(_cast.Sara, slow);
        GoTo(14);

        WorkReport report = await ReadAsync(_cast.Sara);

        Assert.Equal(new ReviewFigures { Asked = 3, Late = 2, TypicalAnswer = TimeSpan.FromHours(38), TypicalDaysLate = 1.5, Waiting = 1, WaitingLate = 1, Listed = ReportNumberSet.Of(ReportNumber.Asked, ReportNumber.Late, ReportNumber.Answered, ReportNumber.Waiting) }, report.Reviews);
        Assert.Equal(new ReviewFigures(), (await ReadAsync(_cast.Huda)).Reviews);
    }

    [Fact]
    public async Task A_late_review_belongs_to_whoever_answered_it_also_when_it_reached_them_late()
    {
        long task = await RequestedAsync(_cast.Sara);
        GoTo(14);
        await _cast.Sara.Reviews.HandAsync(new HandReviewForm { TaskId = task, DeliverableId = (await OnlyAsync(task)).Id, TargetId = _cast.Huda.Id }, Ct);
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromHours(1));
        await AnswerAsync(_cast.Huda, task);

        Assert.Equal((1, 0), await AskedAndLateAsync(_cast.Sara));
        ReviewFigures huda = (await ReadAsync(_cast.Huda)).Reviews;
        Assert.Equal((1, 1, TimeSpan.FromHours(1)), (huda.Asked, huda.Late, huda.TypicalAnswer));
    }

    [Fact]
    public async Task Declining_or_changing_reviewers_leaves_a_late_review_to_whoever_still_has_it()
    {
        long declined = await RequestedAsync(_cast.Sara, _cast.Huda);
        long changed = await RequestedAsync(_cast.Sara);
        GoTo(14);
        await _cast.Sara.Reviews.DeclineAsync(new DeclineReviewForm { TaskId = declined, DeliverableId = (await OnlyAsync(declined)).Id, Comment = "On leave" }, Ct);
        await _cast.Mona.Reviews.ChangeRequestAsync(Request(changed, new DeliverableForm { Id = (await OnlyAsync(changed)).Id, ReviewerIds = [_cast.Huda.Id], DueDate = Day(10) }), Ct);

        Assert.Equal((2, 0), await AskedAndLateAsync(_cast.Sara));
        Assert.Equal((2, 2), await AskedAndLateAsync(_cast.Huda));
    }

    [Fact]
    public async Task Someone_whose_answer_is_no_longer_needed_is_not_late_while_a_required_reviewer_is_waited_on()
    {
        await _cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _cast.ProjectId, RequiredReviewerIds = [_cast.Lina.Id] }, Ct);
        long task = await RequestedAsync(new DeliverableForm { ReviewerIds = [_cast.Lina.Id, _cast.Huda.Id, _cast.Sara.Id], Rule = ApprovalRule.AnyOne });
        GoTo(14);
        await AnswerAsync(_cast.Huda, task);

        Assert.Equal((1, 0), await AskedAndLateAsync(_cast.Sara));
        Assert.Equal((1, 1), await AskedAndLateAsync(_cast.Huda));
        Assert.Equal((1, 1), await AskedAndLateAsync(_cast.Lina));
    }

    [Fact]
    public async Task An_answer_given_after_the_round_was_decided_counts_in_the_time_to_answer_and_makes_nobody_late()
    {
        long task = await RequestedAsync(_cast.Sara, _cast.Huda);
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromHours(1));
        await AnswerAsync(_cast.Huda, (task, Verdict.RequestChanges));
        GoTo(14);
        await AnswerAsync(_cast.Sara, task);

        Assert.Equal(new ReviewFigures { Asked = 1, TypicalAnswer = TimeSpan.FromDays(4), Listed = ReportNumberSet.Of(ReportNumber.Asked, ReportNumber.Answered) }, (await ReadAsync(_cast.Sara)).Reviews);
    }

    [Fact]
    public async Task Routing_starts_the_person_s_date_and_time_over()
    {
        long task = await RequestedAsync(new DeliverableForm { TeamId = _cast.ArtId });
        GoTo(14);
        await _cast.Lina.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = task, DeliverableId = (await OnlyAsync(task)).Id, TargetId = _cast.Sara.Id }, Ct);
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromHours(2));
        await AnswerAsync(_cast.Sara, task);

        ReviewFigures sara = (await ReadAsync(_cast.Sara)).Reviews;
        Assert.Equal((1, 0, TimeSpan.FromHours(2)), (sara.Asked, sara.Late, sara.TypicalAnswer));
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        RoundAsk team = Assert.Single(db.RoundAsks, ask => ask.TeamId == _cast.ArtId);
        Assert.Equal((AskEnding.Routed, Day(10), At(14)), (team.Ending, team.DueDate, team.EndedAt));
    }

    [Fact]
    public async Task A_date_moved_while_the_review_waits_decides_whether_it_was_late()
    {
        long later = await RequestedAsync(_cast.Sara);
        long sooner = await RequestedAsync(new DeliverableForm { ReviewerIds = [_cast.Huda.Id], DueDate = Day(17) });
        GoTo(9);
        await _cast.Mona.Reviews.ChangeRequestAsync(Request(later, new DeliverableForm { Id = (await OnlyAsync(later)).Id, ReviewerIds = [_cast.Sara.Id], DueDate = Day(15) }), Ct);
        await _cast.Mona.Reviews.ChangeRequestAsync(Request(sooner, new DeliverableForm { Id = (await OnlyAsync(sooner)).Id, ReviewerIds = [_cast.Huda.Id], DueDate = Day(10) }), Ct);
        GoTo(14);
        await AnswerAsync(_cast.Sara, later);
        await AnswerAsync(_cast.Huda, sooner);

        Assert.Equal((1, 0), await AskedAndLateAsync(_cast.Sara));
        Assert.Equal((1, 1), await AskedAndLateAsync(_cast.Huda));
    }

    [Fact]
    public async Task A_new_round_asks_again_and_a_cancelled_review_waits_no_longer()
    {
        long task = await RequestedAsync(_cast.Sara);
        await AnswerAsync(_cast.Sara, (task, Verdict.RequestChanges));
        await _cast.Mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = task, DeliverableId = (await OnlyAsync(task)).Id }, Ct);

        ReviewFigures again = (await ReadAsync(_cast.Sara)).Reviews;
        await _cast.Mona.Reviews.CancelRequestAsync(task, Ct);
        ReviewFigures cancelled = (await ReadAsync(_cast.Sara)).Reviews;

        Assert.Equal((2, 1), (again.Asked, again.Waiting));
        Assert.Equal((2, 0, 0), (cancelled.Asked, cancelled.Waiting, cancelled.Late));
    }

    [Fact]
    public async Task A_decision_is_counted_like_a_review_and_ends_when_it_is_answered_or_withdrawn()
    {
        long answered = await DecisionAskedAsync();
        long withdrawn = await DecisionAskedAsync();
        GoTo(14);
        await DecideAsync(answered);
        await _cast.Mona.DecisionRequests.WithdrawAsync(new WithdrawDecisionRequestForm { TaskId = withdrawn, DecisionRequestId = await DecisionIdAsync(withdrawn) }, Ct);

        ReviewFigures sara = (await ReadAsync(_cast.Sara)).Reviews;

        Assert.Equal((2, 2, 0, TimeSpan.FromDays(4)), (sara.Asked, sara.Late, sara.Waiting, sara.TypicalAnswer));
    }

    [Fact]
    public async Task Undoing_a_completion_that_withdrew_a_request_leaves_no_second_ask()
    {
        long task = await DecisionAskedAsync();
        StatusChangeResult completed = await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);
        Assert.Equal(0, (await ReadAsync(_cast.Sara)).Reviews.Waiting);
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));

        await _cast.Mona.Undo.UndoAsync(completed.UndoToken!.Value, Ct);
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(59));
        await DecideAsync(task);

        ReviewFigures sara = (await ReadAsync(_cast.Sara)).Reviews;
        Assert.Equal((1, 0, TimeSpan.FromHours(1)), (sara.Asked, sara.Waiting, sara.TypicalAnswer));
    }

    [Fact]
    public async Task Two_answers_at_once_end_one_ask_once()
    {
        long task = await RequestedAsync(_cast.Sara, _cast.Huda);
        await _cast.Workspace.WhileHeldAsync($"SELECT 1 FROM tasks WHERE id = {task} FOR NO KEY UPDATE",
            () => AnswerAsync(_cast.Sara, task), () => AnswerAsync(_cast.Huda, task));
        long decision = await DecisionAskedAsync();
        await _cast.Workspace.WhileHeldAsync($"SELECT 1 FROM tasks WHERE id = {decision} FOR NO KEY UPDATE", () => TryDecideAsync(decision), () => TryDecideAsync(decision));

        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        Assert.Equal([(task, _cast.Sara.Id), (task, _cast.Huda.Id), (decision, _cast.Sara.Id)],
            db.RoundAsks.Where(ask => ask.Ending == AskEnding.Answered).AsEnumerable().OrderBy(ask => ask.TaskId).ThenBy(ask => ask.PersonId).Select(ask => (ask.TaskId, ask.PersonId!.Value)));
        Assert.Equal(3, db.RoundAsks.Count());
    }

    [Fact]
    public async Task Asks_on_a_deleted_task_are_left_out_until_it_is_restored_and_go_when_it_is_purged()
    {
        long task = await RequestedAsync(_cast.Sara);
        IDeletionService deletion = _cast.Workspace.Server.Api<IDeletionService>(_cast.Workspace.Admin.Browser);
        DeletedItemForm form = new() { Kind = DeletedKind.Task, Id = task };

        await deletion.DeleteTaskAsync(task, Ct);
        Assert.Equal(0, (await ReadAsync(_cast.Sara)).Reviews.Asked);

        await deletion.RestoreAsync(form, Ct);
        Assert.Equal((1, 1), await AskedAndWaitingAsync(_cast.Sara));

        await deletion.DeleteTaskAsync(task, Ct);
        await deletion.PurgeAsync(form, Ct);
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        Assert.Empty(db.RoundAsks);
    }

    [Fact]
    public async Task Asks_stay_counted_once_their_deliverable_is_removed()
    {
        long task = await RequestedAsync(new DeliverableForm { Name = "Code", ReviewerIds = [_cast.Sara.Id] }, new DeliverableForm { Name = "Art", ReviewerIds = [_cast.Huda.Id] });
        DeliverableView kept = (await _cast.Mona.Tasks.GetTaskAsync(task, Ct)).Review!.Deliverables.Single(deliverable => deliverable.Name == "Art");

        await _cast.Mona.Reviews.ChangeRequestAsync(Request(task, new DeliverableForm { Id = kept.Id, Name = "Art", ReviewerIds = [_cast.Huda.Id] }), Ct);

        Assert.Equal((1, 0), await AskedAndWaitingAsync(_cast.Sara));
        Assert.Equal((1, 1), await AskedAndWaitingAsync(_cast.Huda));
    }

    [Theory]
    [InlineData(ReportPeriod.FourWeeks, "2026-11-11", 28)]
    [InlineData(ReportPeriod.ThreeMonths, "2026-09-09", 91)]
    [InlineData(ReportPeriod.SixMonths, "2026-06-09", 183)]
    [InlineData(ReportPeriod.TwelveMonths, "2025-12-09", 365)]
    public async Task A_period_ends_today_and_is_set_beside_as_many_days_before_it(ReportPeriod period, string from, int days)
    {
        ReportDates dates = (await ReadAsync(_cast.Sara, new ReportQuery { Period = period })).Dates;

        Assert.Equal((DateOnly.Parse(from, CultureInfo.InvariantCulture), Day(8), days), (dates.From, dates.To, dates.Days));
        Assert.Equal((dates.From.AddDays(-days), dates.From.AddDays(-1)), (dates.Before().From, dates.Before().To));
    }

    [Fact]
    public async Task A_review_counts_in_the_period_it_was_asked_in_beside_the_period_before()
    {
        long earlier = await RequestedAsync(_cast.Sara);
        await RequestedAsync(_cast.Sara);
        await AnswerAsync(_cast.Sara, earlier);
        GoTo(8 + 28);
        await RequestedAsync(_cast.Sara);

        WorkReport report = await ReadAsync(_cast.Sara, new ReportQuery { Period = ReportPeriod.FourWeeks });
        WorkReport own = await ReadAsync(_cast.Sara, new ReportQuery { Period = ReportPeriod.OwnDates, From = Day(8), To = Day(8) });

        Assert.Equal((1, 0, 1), (report.Reviews.Asked, report.Reviews.Late, report.Reviews.Waiting));
        Assert.Equal((2, 1, 1, 0), (report.ReviewsBefore.Asked, report.ReviewsBefore.Late, report.ReviewsBefore.Waiting, report.ReviewsBefore.WaitingLate));
        Assert.Equal((2, 1, 1), (own.Reviews.Asked, own.Reviews.Waiting, own.Reviews.WaitingLate));
        Assert.Equal(0, own.ReviewsBefore.Asked);
    }

    [Fact]
    public async Task It_tells_the_whole_Cycle_time_of_the_tasks_the_reader_had_at_completion_and_of_nobody_else_s()
    {
        long handed = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Sketch the hero");
        long kept = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Paint the hero");
        GoTo(9);
        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = kept, Status = WorkStatus.Done }, Ct);
        await _cast.Mona.AssignAsync(handed, _cast.Huda.Id);
        GoTo(10);
        await _cast.Huda.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = handed, Status = WorkStatus.Done }, Ct);

        CycleFigures mona = (await ReadAsync(_cast.Mona)).Tasks;
        CycleFigures huda = (await ReadAsync(_cast.Huda)).Tasks;

        Assert.Equal((1, TimeSpan.FromDays(1)), (mona.Completed, mona.Typical));
        Assert.Equal((1, TimeSpan.FromDays(2)), (huda.Completed, huda.Typical));
        Assert.Equal(new CycleFigures(), (await ReadAsync(_cast.Lina)).Tasks);
    }

    [Fact]
    public async Task A_completed_task_given_to_someone_else_stays_in_the_Report_of_whoever_completed_it()
    {
        long task = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Sketch the hero");
        GoTo(9);
        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);
        GoTo(10);
        await _cast.Mona.AssignAsync(task, _cast.Huda.Id);

        CycleFigures mona = (await ReadAsync(_cast.Mona)).Tasks;

        Assert.Equal((1, TimeSpan.FromDays(1)), (mona.Completed, mona.Typical));
        Assert.Equal(new CycleFigures(), (await ReadAsync(_cast.Huda)).Tasks);
    }

    [Fact]
    public async Task Dates_missing_out_of_order_or_out_of_range_are_refused()
    {
        ReportQuery[] refused =
        [
            new() { Period = ReportPeriod.OwnDates },
            new() { Period = ReportPeriod.OwnDates, From = Day(3) },
            new() { Period = ReportPeriod.OwnDates, From = Day(3), To = Day(2) },
            new() { Period = ReportPeriod.OwnDates, From = DateOnly.MinValue, To = DateOnly.MinValue },
            new() { Period = ReportPeriod.OwnDates, From = DateOnly.MaxValue, To = DateOnly.MaxValue },
            new() { Period = ReportPeriod.OwnDates, From = Day(1).AddDays(-ReportQuery.MAX_DAYS), To = Day(1) },
            new() { Period = (ReportPeriod)99 },
        ];

        foreach (ReportQuery query in refused)
            await TestWorkspace.AssertRefusedAsync(Refusal.InvalidReportPeriod, () => ReadAsync(_cast.Sara, query));
    }

    [Fact]
    public async Task An_agent_has_no_tool_for_Reports_and_its_token_opens_no_web_API_to_read_one()
    {
        Connected agent = await _cast.Workspace.Server.Agents.ConnectAsync(_cast.Workspace.Admin.Browser);
        await using McpClient client = await _cast.Workspace.Server.Agents.OpenMcpAsync(agent.AccessToken);
        HttpClient bearer = _cast.Workspace.Server.CreateClient();
        bearer.DefaultRequestHeaders.Authorization = new("Bearer", agent.AccessToken);

        IList<McpClientTool> tools = await client.ListToolsAsync(cancellationToken: Ct);

        Assert.DoesNotContain(tools, tool => tool.Name.Contains("report", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(HttpStatusCode.Unauthorized, (await bearer.PostAsJsonAsync("/api/app/ReportService/GetMine", new { }, Ct)).StatusCode);
    }

    private static DateOnly Day(int day) => new(2026, 12, day);

    private static DateTimeOffset At(int day) => HasanaServer.START.AddDays(day - HasanaServer.START.Day);

    private void GoTo(int day) => _cast.Workspace.Server.Clock.Advance(At(day) - _cast.Workspace.Server.Clock.GetUtcNow());

    private Task<WorkReport> ReadAsync(TestWorkspace.Member reader, ReportQuery? query = null) =>
        _cast.Workspace.Server.Api<IReportService>(_cast.Workspace.Server.CreateSessionBrowser(reader.Id)).GetMineAsync(query ?? new ReportQuery(), Ct);

    private async Task<(int Asked, int Late)> AskedAndLateAsync(TestWorkspace.Member reader)
    {
        ReviewFigures figures = (await ReadAsync(reader)).Reviews;
        return (figures.Asked, figures.Late);
    }

    private async Task<(int Asked, int Waiting)> AskedAndWaitingAsync(TestWorkspace.Member reader)
    {
        ReviewFigures figures = (await ReadAsync(reader)).Reviews;
        return (figures.Asked, figures.Waiting);
    }

    private static RequestApprovalForm Request(long taskId, params DeliverableForm[] deliverables) => new() { TaskId = taskId, Deliverables = deliverables.ToList() };

    /// <summary>A new task of Mona's in review with <paramref name="reviewers" />, all of whom must approve.</summary>
    private Task<long> RequestedAsync(params TestWorkspace.Member[] reviewers) => RequestedAsync(new DeliverableForm { ReviewerIds = reviewers.Select(reviewer => reviewer.Id).ToList() });

    private async Task<long> RequestedAsync(params DeliverableForm[] deliverables)
    {
        long task = await MonasTaskAsync();
        await AsMona<IReviewService>().RequestApprovalAsync(Request(task, deliverables), Ct);
        return task;
    }

    /// <summary>A new task of Mona's that waits on a decision of Sara's.</summary>
    private async Task<long> DecisionAskedAsync()
    {
        long task = await MonasTaskAsync();
        await _cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = task, Question = "Which colour?", DeciderId = _cast.Sara.Id }, Ct);
        return task;
    }

    private async Task<long> MonasTaskAsync()
    {
        long task = await AsMona<ITaskService>().QuickAddAsync(new QuickAddForm { ProjectId = _cast.ProjectId, Name = "Sketch the hero" }, Ct);
        await AsMona<ITaskService>().AssignTaskAsync(new AssignTaskForm { TaskId = task, PersonId = _cast.Mona.Id }, Ct);
        return task;
    }

    /// <summary>A service called as Mona in a session the moved clock has not ended.</summary>
    private T AsMona<T>() where T : class => _cast.Workspace.Server.Api<T>(_cast.Workspace.Server.CreateSessionBrowser(_cast.Mona.Id));

    private async Task<DeliverableView> OnlyAsync(long taskId) => Assert.Single((await _cast.Mona.Tasks.GetTaskAsync(taskId, Ct)).Review!.Deliverables);

    private Task AnswerAsync(TestWorkspace.Member reviewer, long taskId) => AnswerAsync(reviewer, (taskId, Verdict.Approve));

    private async Task AnswerAsync(TestWorkspace.Member reviewer, (long TaskId, Verdict Verdict) answer)
    {
        DeliverableView deliverable = await OnlyAsync(answer.TaskId);
        await reviewer.Reviews.GiveVerdictAsync(
            new VerdictForm { TaskId = answer.TaskId, DeliverableId = deliverable.Id, Round = deliverable.Rounds.Count, Verdict = answer.Verdict, Comment = "Seen" }, Ct);
    }

    private async Task<long> DecisionIdAsync(long taskId) => Assert.Single((await _cast.Mona.Tasks.GetTaskAsync(taskId, Ct)).DecisionRequests!).Id;

    private async Task DecideAsync(long taskId)
    {
        DecisionRequestView decision = Assert.Single((await _cast.Sara.Tasks.GetTaskAsync(taskId, Ct)).DecisionRequests!);
        await _cast.Sara.DecisionRequests.DecideAsync(
            new DecideForm { TaskId = taskId, DecisionRequestId = decision.Id, Version = decision.Version, Outcome = DecisionOutcome.Answered, Answer = "Blue" }, Ct);
    }

    /// <summary>Decides unless another answer came first.</summary>
    private async Task TryDecideAsync(long taskId)
    {
        try
        {
            await DecideAsync(taskId);
        }
        catch (RefusedException)
        {
        }
    }
}
