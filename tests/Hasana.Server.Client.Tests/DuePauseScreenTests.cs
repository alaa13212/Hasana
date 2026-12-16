using System.Globalization;
using Bunit;
using Hasana.Application.Decisions;
using Hasana.Application.Projects;
using Hasana.Application.Reviews;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Teams;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class DuePauseScreenTests : LocalisedContextBase
{
    private static readonly DateOnly DUE = new(2026, 12, 9);
    private static readonly DateTimeOffset SUBMITTED = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    public DuePauseScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
    }

    [Theory]
    [InlineData("en", "Submitted on time", "waiting on", ", Design", "for 2d")]
    [InlineData("ar", "سُلّمت في موعدها", "بانتظار", "، Design", "منذ يومَي عمل")]
    public void A_paused_task_reads_who_is_waited_on_in_grey_and_is_not_late(string code, string submitted, string waiting, string team, string duration)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Show(Detail(new DuePauseView(0, 2, [DefaultServerAnswers.SARA], [new TeamSummary(3, "Design", null, TeamRights.NONE)])));

        string line = pane.Find("#task-due-pause").TextContent;
        Assert.Contains(submitted, line);
        Assert.Contains(waiting, line);
        Assert.Contains(DefaultServerAnswers.SARA.Name, line);
        Assert.Contains(team, System.Text.RegularExpressions.Regex.Replace(line, @"\s*([,،])\s*", "$1 "));
        Assert.Contains(duration, line);
        Assert.Contains("text-muted", pane.Find("#task-due-date").GetAttribute("class"));
        Assert.Empty(pane.FindAll("#task-late-badge"));
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "Submitted 1d late", "since today")]
    [InlineData("ar", "سُلّمت متأخرة بيوم عمل", "منذ اليوم")]
    public void Work_submitted_late_keeps_its_late_days_beside_the_team_waited_on(string code, string submitted, string duration)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Show(Detail(new DuePauseView(1, 0, [], [new TeamSummary(3, "Design", null, TeamRights.NONE)])));

        string line = pane.Find("#task-due-pause").TextContent;
        Assert.Contains(submitted, line);
        Assert.Contains("Design", line);
        Assert.Contains(duration, line);
    }

    [Theory]
    [InlineData("en", "Due date paused")]
    [InlineData("ar", "تاريخ الاستحقاق متوقف مؤقتًا")]
    public void A_paused_date_in_a_list_is_grey_with_a_pause_mark(string code, string paused)
    {
        UseLanguage(code);
        TaskRow row = new(1, "Task", WorkStatus.InReview, 0, DueDate: DUE, IsPaused: true);
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default),
            new ProjectDetail(1, "Release", ProjectKind.Delivery, ProjectVisibility.Public, 1, "Team", true,
                TaskFilter.All, 14, null, [new SectionView(null, null, [row])]));

        IRenderedComponent<ProjectPage> page = Render<ProjectPage>(parameters => parameters.Add(component => component.ProjectId, 1));

        AngleSharp.Dom.IElement date = page.Find($"[title='{paused}']");
        Assert.Contains(DUE.ToString("d", CultureInfo.CurrentCulture), date.TextContent);
        Assert.Contains("text-muted", date.GetAttribute("class"));
        Assert.DoesNotContain("text-error", date.GetAttribute("class"));
        Assert.NotNull(date.QuerySelector("svg"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Review due", "Late", "Close as Rejected", "Rework")]
    [InlineData("ar", "المراجعة مطلوبة بحلول", "متأخرة", "إغلاق بوصفها مرفوضة", "إعادة العمل")]
    public void A_late_review_shows_as_the_reviewers_and_rejected_work_offers_two_buttons(string code, string due, string late, string close, string rework)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Show(Detail() with { Review = Review(ReviewOutcome.Pending) });

        Assert.StartsWith(due, pane.Find("#deliverable-due-5").TextContent);
        Assert.Contains(late, pane.Find($"#reviewer-5-{DefaultServerAnswers.SARA.Id}").TextContent);
        Assert.Empty(pane.FindAll("#close-rejected"));

        pane = Show(Detail() with { Status = WorkStatus.ReviewRejected, Review = Review(ReviewOutcome.Rejected) });

        Assert.Equal(close, pane.Find("#close-rejected").TextContent.Trim());
        Assert.Equal(rework, pane.Find("#rework-rejected").TextContent.Trim());
        pane.Find("#rework-rejected").Click();
        TaskStatusForm sent = Assert.Single(Server.Sent<ITaskService, TaskStatusForm>(service => service.SetStatusAsync(default!, default)));
        Assert.Equal(WorkStatus.InProgress, sent.Status);
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "Review due date", "Late")]
    [InlineData("ar", "موعد المراجعة", "متأخرة")]
    public void Asking_for_a_review_fills_in_a_Review_due_date_and_a_late_decision_says_so(string code, string label, string late)
    {
        UseLanguage(code);
        DecisionRoundView round = new(1, DefaultServerAnswers.OMAR, DefaultServerAnswers.SARA, "Which colour?", string.Empty, DUE, [], SUBMITTED);
        IRenderedComponent<TaskPane> pane = Show(Detail() with { DecisionRequests = [new DecisionRequestView(7, 1, false, true, true, false, [round], IsLate: true)] });

        Assert.Contains(label, pane.Find("#request-approval-form").TextContent);
        Assert.Equal(late, pane.Find("#decision-late-7").TextContent);
    }

    private static TaskDetail Detail(DuePauseView? pause = null) =>
        DefaultServerAnswers.SETUP_TASK_DETAIL with { DueDate = DUE, CanEditDueDate = false, Pause = pause };

    private static WorkReviewView Review(ReviewOutcome outcome)
    {
        bool isPending = outcome == ReviewOutcome.Pending;
        DeliverableView deliverable = new(5, string.Empty, false, ApprovalRule.All, outcome, false, 0, 1,
            [new ReviewerView(DefaultServerAnswers.SARA)], isPending ? [DefaultServerAnswers.SARA] : [],
            [new ReviewRoundView(1, DefaultServerAnswers.OMAR, SUBMITTED, [])], IsPending: isPending, DueDate: DUE, IsLate: isPending);
        return new WorkReviewView(outcome, false, [deliverable]);
    }

    private IRenderedComponent<TaskPane> Show(TaskDetail detail)
    {
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), detail);
        return Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, detail.Id));
    }
}
