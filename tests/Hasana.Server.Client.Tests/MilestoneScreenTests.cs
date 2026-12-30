using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class MilestoneScreenTests : LocalisedContextBase
{
    private static readonly DateOnly DUE = new(2026, 12, 25);
    private static readonly PersonSummary MONA = new(8, "Mona Al-Saud", "mona@alnoor.example");

    private readonly StubBrowserElements _elements = new();

    public MilestoneScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
        Server.Answer<ITaskService>(service => service.SetMilestoneAsync(default!, default));
        Services.AddSingleton<TimeProvider>(new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DefaultServerAnswers.POSTED));
    }

    [Theory]
    [InlineData("en", "Mark as milestone", "Make it a task again")]
    [InlineData("ar", "تحديد كمعلم", "إعادتها مهمة عادية")]
    public void An_editor_marks_a_task_a_Milestone_from_the_pane_s_menu_and_makes_it_a_task_again(string code, string mark, string unmark)
    {
        UseLanguage(code);
        Answer(DefaultServerAnswers.BARE_TASK_DETAIL with { CanMarkMilestone = true });
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, 1));

        pane.Find("#task-actions-button").Click();
        Assert.Equal(mark, pane.Find("#mark-milestone").TextContent.Trim());
        pane.Find("#mark-milestone").Click();

        Answer(DefaultServerAnswers.BARE_TASK_DETAIL with { CanMarkMilestone = true, IsMilestone = true });
        pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, 1));
        pane.Find("#task-actions-button").Click();
        Assert.Equal(unmark, pane.Find("#mark-milestone").TextContent.Trim());
        pane.Find("#mark-milestone").Click();

        Assert.Equal([(1L, true), (1L, false)], Marked().Select(form => (form.TaskId, form.IsMilestone)));
    }

    [Theory]
    [InlineData("en", true, 0, "The Start date 20 Dec will be removed.")]
    [InlineData("en", false, -3, "The original due date 22 Dec will be removed.")]
    [InlineData("en", true, -3, "The Start date 20 Dec and the original due date 22 Dec will be removed.")]
    [InlineData("ar", true, -3, "سيُزال تاريخ البدء 20 ديسمبر وتاريخ الاستحقاق الأصلي 22 ديسمبر.")]
    public void Marking_a_task_whose_dates_would_go_names_them_and_asks_first(string code, bool hasStart, int originalOffset, string question)
    {
        UseLanguage(code);
        Answer(DefaultServerAnswers.BARE_TASK_DETAIL with { CanMarkMilestone = true, DueDate = DUE, OriginalDueDate = DUE.AddDays(originalOffset), StartDate = hasStart ? DUE.AddDays(-5) : null });
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, 1));

        pane.Find("#task-actions-button").Click();
        pane.Find("#mark-milestone").Click();

        Assert.Equal(["mark-milestone-dialog"], _elements.OpenedDialogs);
        Assert.Equal(question, pane.Find("#mark-milestone-dialog p").TextContent.Trim());
        Assert.Empty(Marked());
        AssertFitsAPhone(pane);

        pane.Find("#mark-milestone-confirm").Click();

        Assert.True(Assert.Single(Marked()).IsMilestone);
    }

    [Theory]
    [InlineData("en", "Milestone")]
    [InlineData("ar", "معلم")]
    public void A_Milestone_s_tick_is_a_diamond_that_says_so(string code, string milestone)
    {
        UseLanguage(code);

        IRenderedComponent<CompletionCheck> check = Render<CompletionCheck>(parameters => parameters
            .Add(component => component.Task, new TaskRow(1, "Ship the beta", WorkStatus.ToDo, 0, IsMilestone: true))
            .Add(component => component.CanEdit, true));

        Assert.Contains("is-milestone", check.Find("#check-1").ClassList);
        Assert.Equal(milestone, check.Find("#check-1").GetAttribute("aria-description"));
    }

    [Fact]
    public void A_reader_who_may_not_mark_it_sees_no_mark_button()
    {
        UseLanguage("en");
        Answer(DefaultServerAnswers.BARE_TASK_DETAIL with { CanDelete = true });

        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, 1));
        pane.Find("#task-actions-button").Click();

        Assert.Empty(pane.FindAll("#mark-milestone"));
    }

    [Theory]
    [InlineData("en", "Milestone", "Milestone date")]
    [InlineData("ar", "معلم", "تاريخ المعلم")]
    public void A_late_Milestone_shows_its_red_diamond_and_a_plain_date_with_no_pushes_in_the_pane(string code, string milestone, string date)
    {
        UseLanguage(code);
        Answer(DefaultServerAnswers.BARE_TASK_DETAIL with { IsMilestone = true, IsLate = true, DueDate = DUE, PushCount = 2, CanEditDueDate = true });

        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, 1));

        Assert.Equal(milestone, pane.Find("#task-milestone").TextContent.Trim());
        Assert.Contains("text-error", pane.Find("#task-milestone").ClassList);
        Assert.Contains(date, pane.Markup);
        Assert.Equal(Written(DUE), pane.Find("button#task-due-date .text-error").TextContent);
        Assert.Empty(pane.FindAll(".push-count"));
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "Only Delivery projects have milestones.")]
    [InlineData("ar", "المعالم لمشاريع التسليم فقط.")]
    public void A_refused_mark_says_why(string code, string why)
    {
        UseLanguage(code);
        Answer(DefaultServerAnswers.BARE_TASK_DETAIL with { CanMarkMilestone = true });
        Server.Refuse<ITaskService>(service => service.SetMilestoneAsync(default!, default), Refusal.MilestoneNeedsDeliveryProject);
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, 1));

        pane.Find("#task-actions-button").Click();
        pane.Find("#mark-milestone").Click();

        Assert.Contains(why, pane.Markup);
    }

    [Theory]
    [InlineData("en", "Milestones", "1 of 3 milestones reached", "Reached", "Late", "No date", "All milestones")]
    [InlineData("ar", "المعالم", "تحقق 1 من 3 من المعالم", "تحقّق", "متأخر", "بلا تاريخ", "كل المعالم")]
    public void The_Overview_shows_Milestone_progress_and_the_next_Milestones(string code, string heading, string progress, string reached, string late, string undated, string all)
    {
        UseLanguage(code);
        MilestoneView[] listed =
        [
            new(31, "Lock the script", DUE.AddDays(-20), IsReached: true, IsLate: false),
            new(32, "Ship the beta", DUE.AddDays(-1), IsReached: false, IsLate: true),
            new(33, "Launch", null, IsReached: false, IsLate: false),
        ];

        IRenderedComponent<ProjectMilestonesCard> card = Card(new ProjectMilestones(new MilestoneProgress(3, 1, listed[1]), listed));

        Assert.Equal(heading, card.Find("#project-milestones-card h2").TextContent.Trim());
        Assert.Equal(progress, card.Find("#milestone-progress .sr-only").TextContent);
        Assert.Equal(["overview-milestone-31", "overview-milestone-32", "overview-milestone-33"], card.FindAll("#overview-milestones > li").Select(item => item.Id));
        Assert.Contains(reached, card.Find("#overview-milestone-31").TextContent);
        Assert.Contains(late, card.Find("#overview-milestone-32").TextContent);
        Assert.Contains(undated, card.Find("#overview-milestone-33").TextContent);
        Assert.Equal(all, card.Find("#project-milestones-all").TextContent);
        Assert.Contains("filter=", card.Find("#project-milestones-all").GetAttribute("href"));
        AssertFitsAPhone(card);
    }

    [Theory]
    [InlineData("en", "No milestones yet.")]
    [InlineData("ar", "لا توجد معالم بعد.")]
    public void The_Overview_says_when_the_reader_may_see_none_of_the_project_s_Milestones(string code, string none)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectMilestonesCard> empty = Card(new ProjectMilestones(MilestoneProgress.None, []));

        Assert.Contains(none, empty.Find("#project-milestones-card").TextContent);
        Assert.Empty(empty.FindAll("#milestone-progress, #project-milestones-all"));
    }

    [Fact]
    public void The_Milestone_progress_track_is_neutral_so_none_reached_does_not_read_as_complete()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectMilestonesCard> card = Card(new ProjectMilestones(new MilestoneProgress(1, 0, null), []));

        Assert.DoesNotContain("progress-success", card.Find("progress").ClassName);
    }

    [Fact]
    public void The_Overview_tab_shows_the_Milestones_card_only_when_the_project_has_Milestones_to_show()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL);
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.OverviewPathOf(DefaultServerAnswers.LAUNCH));

        Assert.Empty(CardsWith(MilestoneProgress.None));
        Assert.Single(CardsWith(new MilestoneProgress(1, 0, null)));

        IReadOnlyList<AngleSharp.Dom.IElement> CardsWith(MilestoneProgress progress)
        {
            Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default),
                DefaultServerAnswers.LAUNCH_OVERVIEW with { Milestones = new ProjectMilestones(progress, []) });
            return Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH)).FindAll("#project-milestones-card");
        }
    }

    [Theory]
    [InlineData("en", "marked the task a milestone", "changed the milestone date from")]
    [InlineData("ar", "حدّد المهمة كمعلم", "غيّر تاريخ المعلم من")]
    public void The_task_history_tells_a_mark_and_a_Milestone_date_change(string code, string marked, string moved)
    {
        UseLanguage(code);

        Assert.Contains(marked, Sentence(new ActivityView(MONA.AsActor(), default, ActivityKind.MilestoneMarked, null, null, null)).Markup);
        IRenderedComponent<ActivitySentence> change = Sentence(new ActivityView(MONA.AsActor(), default, ActivityKind.MilestoneDateChanged, "2026-12-20", "2026-12-25", null));
        Assert.Contains(moved, change.Markup);
        Assert.Contains(Written(DUE), change.Markup);
    }

    [Theory]
    [InlineData("en", "reached the milestone {0}", "moved the milestone {0} from {1} to {2}")]
    [InlineData("ar", "حقّق المعلم {0}", "نقل المعلم {0} من {1} إلى {2}")]
    public void The_Project_activity_tells_a_Milestone_reached_and_moved(string code, string reached, string moved)
    {
        UseLanguage(code);
        ProjectActivityView[] latest =
        [
            new(MONA.AsActor(), DefaultServerAnswers.POSTED, ProjectActivityKind.MilestoneReached, null, null) { ToLabelOrName = "Ship the beta" },
            new(MONA.AsActor(), DefaultServerAnswers.POSTED, ProjectActivityKind.MilestoneMoved, null, null) { ToLabelOrName = "Ship the beta", FromDate = DUE.AddDays(-5), ToDate = DUE },
        ];

        IRenderedComponent<ProjectActivityList> list = Render<ProjectActivityList>(parameters => parameters
            .Add(activity => activity.ProjectId, DefaultServerAnswers.LAUNCH)
            .Add(activity => activity.Latest, latest));

        string[] lines = list.FindAll(".activity-text").Select(text => text.TextContent.Trim().Replace("\u2068", "").Replace("\u2069", "")).ToArray();
        Assert.Equal(
        [
            $"Mona Al-Saud {string.Format(reached, "Ship the beta")}",
            $"Mona Al-Saud {string.Format(moved, "Ship the beta", Written(DUE.AddDays(-5)), Written(DUE))}",
        ], lines);
    }

    [Theory]
    [InlineData("en", "Your milestone, passed")]
    [InlineData("ar", "معلمك، تجاوز موعده")]
    public void The_Today_strip_marks_a_passed_Milestone_of_the_assignee_s(string code, string passed)
    {
        UseLanguage(code);
        Server.Answer<IMyWorkService, TodayView>(service => service.GetTodayAsync(default),
            new TodayView([new TodayTask(11, "Ship the beta", DUE, true, IsMilestone: true)], [], [], []));

        IRenderedComponent<Home> home = Render<Home>();

        Assert.Contains(passed, home.Find("#today-task-11").TextContent);
        Assert.NotEmpty(home.FindAll("#today-task-11 .due-when .text-error"));
        AssertFitsAPhone(home);
    }

    private IRenderedComponent<ProjectMilestonesCard> Card(ProjectMilestones milestones) =>
        Render<ProjectMilestonesCard>(parameters => parameters.Add(card => card.Milestones, milestones).Add(card => card.AllHref, "/projects/1?filter=x"));

    private IRenderedComponent<ActivitySentence> Sentence(ActivityView entry) => Render<ActivitySentence>(parameters => parameters.Add(component => component.Entry, entry));

    private void Answer(TaskDetail detail)
    {
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), detail);
        Server.Answer<IOrganisationSettingsService, OrganisationSettings>(service => service.GetAsync(default), new OrganisationSettings());
    }

    private IReadOnlyList<MilestoneForm> Marked() => Server.Sent<ITaskService, MilestoneForm>(service => service.SetMilestoneAsync(default!, default));
}
