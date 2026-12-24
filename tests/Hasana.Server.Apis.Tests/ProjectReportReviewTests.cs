using Hasana.Application.Decisions;
using Hasana.Application.Reports;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>How a project's Report counts reviews that pass from one to another. Reviews asked on Tuesday 8 December 2026 are due on the 10th.</summary>
public sealed class ProjectReportReviewTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A task of Mona's in the project.</summary>
    private long _task;

    private ArtReviewersCast _cast = null!;

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtReviewersCast.StartAsync(postgres);
        _task = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task A_review_handed_over_and_answered_late_is_one_late_review()
    {
        await _cast.Mona.RequestApprovalAsync(_task, _cast.Sara);
        GoTo(9);
        await HandAsync((_cast.Sara, _cast.Huda));
        GoTo(14);
        await ApproveAsync(_cast.Huda);

        ProjectReport report = await ReadAsync();

        Assert.Equal((1, 1, 1.0, 0), (report.Reviews.Asked, report.Reviews.Late, report.Reviews.LateShare, report.Reviews.Waiting));
        Assert.Equal(1, await AskedOfAsync(_cast.Sara));
        Assert.Equal(1, await AskedOfAsync(_cast.Huda));
    }

    [Theory]
    [InlineData(15, 0)]
    [InlineData(21, 1)]
    public async Task A_team_s_review_routed_to_a_member_is_one_review_late_by_the_member_s_date(int answeredOn, int late)
    {
        await RequestAsync(new DeliverableForm { TeamId = _cast.ArtId });
        GoTo(14);
        await _cast.Lina.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = _task, DeliverableId = await IdOfAsync(), TargetId = _cast.Sara.Id }, Ct);
        GoTo(answeredOn);
        await ApproveAsync(_cast.Sara);

        Assert.Equal((1, late), await AskedAndLateAsync());
    }

    [Fact]
    public async Task A_review_handed_over_twice_is_one_review_that_ends_with_the_last()
    {
        await _cast.Mona.RequestApprovalAsync(_task, _cast.Sara);
        await HandAsync((_cast.Sara, _cast.Huda));
        GoTo(9);
        await HandAsync((_cast.Huda, _cast.Lina));
        GoTo(14);

        ReviewFigures waiting = (await ReadAsync()).Reviews;
        await ApproveAsync(_cast.Lina);

        Assert.Equal((1, 1, 1, 1), (waiting.Asked, waiting.Late, waiting.Waiting, waiting.WaitingLate));
        Assert.Equal((1, 1), await AskedAndLateAsync());
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        long first = await db.RoundAsks.Where(ask => ask.PersonId == _cast.Sara.Id).Select(ask => ask.Id).SingleAsync(Ct);
        Assert.Equal([null, first, first], await db.RoundAsks.OrderBy(ask => ask.Id).Select(ask => ask.FirstAskId).ToListAsync(Ct));
    }

    [Fact]
    public async Task A_review_handed_back_to_whoever_had_it_first_is_still_one()
    {
        await _cast.Mona.RequestApprovalAsync(_task, _cast.Sara);
        await HandAsync((_cast.Sara, _cast.Huda));
        await HandAsync((_cast.Huda, _cast.Sara));
        await ApproveAsync(_cast.Sara);

        ReviewFigures reviews = (await ReadAsync()).Reviews;

        Assert.Equal((1, 0, 0), (reviews.Asked, reviews.Late, reviews.Waiting));
    }

    [Fact]
    public async Task A_review_belongs_to_the_period_and_the_week_it_was_first_asked_in()
    {
        await _cast.Mona.RequestApprovalAsync(_task, _cast.Sara);
        GoTo(14);
        await HandAsync((_cast.Sara, _cast.Huda));
        GoTo(15);
        await ApproveAsync(_cast.Huda);

        ProjectReport around = await ReadAsync(8, 17);
        ProjectReport after = await ReadAsync(13, 17);

        Assert.Equal([(1, 1), (0, 0)], around.Points.Select(point => (point.Reviews.Asked, point.Reviews.Late)));
        Assert.Equal((0, 1, 1), (after.Reviews.Asked, after.ReviewsBefore.Asked, after.ReviewsBefore.Late));
    }

    [Fact]
    public async Task A_review_handed_over_and_unanswered_is_late_once_its_date_has_passed()
    {
        await _cast.Mona.RequestApprovalAsync(_task, _cast.Sara);
        await HandAsync((_cast.Sara, _cast.Huda));
        Assert.Equal((1, 0), await AskedAndLateAsync());
        GoTo(14);

        ReviewFigures reviews = (await ReadAsync()).Reviews;

        Assert.Equal((1, 1, 1), (reviews.Asked, reviews.Late, reviews.Waiting));
    }

    [Fact]
    public async Task Two_reviewers_asked_separately_are_two_reviews()
    {
        await _cast.Mona.RequestApprovalAsync(_task, _cast.Sara, _cast.Huda);
        await ApproveAsync(_cast.Sara);
        GoTo(14);
        await ApproveAsync(_cast.Huda);

        Assert.Equal((2, 1), await AskedAndLateAsync());
    }

    [Fact]
    public async Task Handing_to_someone_who_already_answered_joins_no_other_ask()
    {
        await _cast.Mona.RequestApprovalAsync(_task, _cast.Sara, _cast.Huda);
        await ApproveAsync(_cast.Huda);
        await _cast.Mona.Reviews.ChangeRequestAsync(Form(new DeliverableForm { Id = await IdOfAsync(), ReviewerIds = [_cast.Sara.Id] }), Ct);
        GoTo(9);
        await HandAsync((_cast.Sara, _cast.Huda));
        GoTo(14);

        ReviewFigures reviews = (await ReadAsync()).Reviews;

        Assert.Equal((2, 0, 0), (reviews.Asked, reviews.Late, reviews.Waiting));
    }

    [Fact]
    public async Task A_routed_decision_whose_ask_opens_again_stays_one()
    {
        await _cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _task, Question = "Which colour?", TeamId = _cast.ArtId }, Ct);
        long decision = Assert.Single((await _cast.Mona.Tasks.GetTaskAsync(_task, Ct)).DecisionRequests!).Id;
        await _cast.Lina.DecisionRequests.RouteAsync(new RouteDecisionForm { TaskId = _task, DecisionRequestId = decision, TargetId = _cast.Sara.Id }, Ct);
        StatusChangeResult completed = await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);
        ReviewFigures withdrawn = (await ReadAsync()).Reviews;

        await _cast.Mona.Undo.UndoAsync(completed.UndoToken!.Value, Ct);
        ReviewFigures reopened = (await ReadAsync()).Reviews;

        Assert.Equal((1, 0), (withdrawn.Asked, withdrawn.Waiting));
        Assert.Equal((1, 1), (reopened.Asked, reopened.Waiting));
    }

    [Fact]
    public async Task Two_deliverables_of_a_task_are_told_apart_also_once_one_is_removed()
    {
        await RequestAsync(new DeliverableForm { Name = "Code", ReviewerIds = [_cast.Sara.Id] }, new DeliverableForm { Name = "Art", ReviewerIds = [_cast.Huda.Id] });
        await HandAsync((_cast.Sara, _cast.Lina), "Code");
        await HandAsync((_cast.Huda, _cast.Sara), "Art");
        await ApproveAsync(_cast.Lina, "Code");
        GoTo(14);
        await ApproveAsync(_cast.Sara, "Art");
        Assert.Equal((2, 1), await AskedAndLateAsync());

        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        await db.Deliverables.Where(deliverable => deliverable.Name == "Code").ExecuteDeleteAsync(Ct);

        Assert.Equal((2, 1), await AskedAndLateAsync());
    }

    private static DateOnly Day(int day) => new(2026, 12, day);

    private void GoTo(int day) => _cast.Workspace.Server.Clock.Advance(HasanaServer.START.AddDays(day - HasanaServer.START.Day) - _cast.Workspace.Server.Clock.GetUtcNow());

    private RequestApprovalForm Form(params DeliverableForm[] deliverables) => new() { TaskId = _task, Deliverables = deliverables.ToList() };

    private Task RequestAsync(params DeliverableForm[] deliverables) => _cast.Mona.Reviews.RequestApprovalAsync(Form(deliverables), Ct);

    /// <summary>The id of the task's deliverable named <paramref name="name" />, or of its only one.</summary>
    private async Task<long> IdOfAsync(string? name = null) =>
        (await _cast.Mona.Tasks.GetTaskAsync(_task, Ct)).Review!.Deliverables.Single(deliverable => name is null || deliverable.Name == name).Id;

    private async Task HandAsync((TestWorkspace.Member From, TestWorkspace.Member To) people, string? name = null) =>
        await people.From.Reviews.HandAsync(new HandReviewForm { TaskId = _task, DeliverableId = await IdOfAsync(name), TargetId = people.To.Id }, Ct);

    private async Task ApproveAsync(TestWorkspace.Member reviewer, string? name = null) =>
        await reviewer.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _task, DeliverableId = await IdOfAsync(name), Round = 1, Verdict = Verdict.Approve }, Ct);

    private Task<ProjectReport> ReadAsync() => ReadAsync(new ReportPeriodQuery());

    private Task<ProjectReport> ReadAsync(int from, int to) => ReadAsync(new ReportPeriodQuery { Period = ReportPeriod.OwnDates, From = Day(from), To = Day(to) });

    private Task<ProjectReport> ReadAsync(ReportPeriodQuery query) => ReportsOf(_cast.Mona).GetProjectAsync(_cast.ProjectId, query, Ct);

    private IReportService ReportsOf(TestWorkspace.Member reader) => _cast.Workspace.Server.Api<IReportService>(_cast.Workspace.Server.CreateSessionBrowser(reader.Id));

    private async Task<int> AskedOfAsync(TestWorkspace.Member reader) => (await ReportsOf(reader).GetMineAsync(new ReportPeriodQuery(), Ct)).Reviews.Asked;

    private async Task<(int Asked, int Late)> AskedAndLateAsync()
    {
        ReviewFigures reviews = (await ReadAsync()).Reviews;
        return (reviews.Asked, reviews.Late);
    }
}
