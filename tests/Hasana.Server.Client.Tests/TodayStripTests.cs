using Bunit;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class TodayStripTests : LocalisedContextBase
{
    private static readonly DateOnly TODAY = new(2026, 12, 8);

    public TodayStripTests()
    {
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(DefaultServerAnswers.POSTED));
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
    }

    [Theory]
    [InlineData("en", "Today", "Your task, late", "3 decisions you owe", "Intake past target", "4 – 7 Dec", "7 Dec")]
    [InlineData("ar", "اليوم", "مهمتك، متأخرة", "3 قرارات مطلوبة منك", "تجاوزت المهلة في طلبات الفريق", "4 – 7 ديسمبر", "7 ديسمبر")]
    public void The_Today_strip_lists_what_to_see_to_at_the_top_of_Home(string code, string title, string late, string decision, string intake, string dates, string due)
    {
        UseLanguage(code);
        Server.Answer<IMyWorkService, TodayView>(service => service.GetTodayAsync(default), new TodayView(
            [new TodayTask(11, "Rig the cape", TODAY.AddDays(-1), true, StartDate: TODAY.AddDays(-4))],
            [new TodayAnswer(new OwedOnTask(12, "Pick a palette", new OwedOfKind(OwedKind.Decision, 3, TODAY)), false)],
            [new TodayIntakeItem(13, "A new prop", 4, "Props")],
            []));

        IRenderedComponent<Home> home = Render<Home>();

        Assert.Equal(title, home.Find("#today h2").TextContent.Trim());
        Assert.Equal(["today-task-11", "today-decision-12", "today-intake-13"], home.FindAll("#today-list > li").Select(item => item.Id));
        Assert.Contains(late, home.Find("#today-task-11").TextContent);
        Assert.Equal(dates, home.Find("#today-task-11 .due-when").TextContent);
        Assert.Equal(due, home.Find("#today-task-11 .text-error").TextContent);
        Assert.Contains(decision, home.Find("#today-decision-12").TextContent);
        Assert.Contains(intake, home.Find("#today-intake-13").TextContent);
        Assert.Equal(Home.PathOf(11), home.Find("#today-task-11 a").GetAttribute("href"));
        Assert.Equal(IntakePage.PathOf(4, 13), home.Find("#today-intake-13 a").GetAttribute("href"));
        Assert.True(home.Markup.IndexOf("id=\"today\"", StringComparison.Ordinal) < home.Markup.IndexOf("id=\"up-next\"", StringComparison.Ordinal));
        AssertFitsAPhone(home);
    }

    [Theory]
    [InlineData("en", "Questions to answer")]
    [InlineData("ar", "أسئلة تنتظر إجابتك")]
    public void Questions_to_answer_show_without_a_date(string code, string words)
    {
        UseLanguage(code);
        Server.Answer<IMyWorkService, TodayView>(service => service.GetTodayAsync(default), new TodayView(
            [], [new TodayAnswer(new OwedOnTask(12, "Pick a palette", new OwedOfKind(OwedKind.WizardRound, 1, null)), false)], [], []));

        IRenderedComponent<Home> home = Render<Home>();

        Assert.Contains(words, home.Find("#today-wizardround-12").TextContent);
        Assert.Empty(home.FindAll("#today-wizardround-12 .due-when"));
        AssertFitsAPhone(home);
    }

    [Theory]
    [InlineData("en", "Nothing is late or due today.")]
    [InlineData("ar", "لا شيء متأخر أو مستحق اليوم.")]
    public void An_empty_Today_strip_says_so(string code, string message)
    {
        UseLanguage(code);

        IRenderedComponent<Home> home = Render<Home>();

        Assert.Equal(message, home.Find("#today p.text-muted").TextContent);
    }

    [Theory]
    [InlineData("en", "Status update, due today", "Status update, late")]
    [InlineData("ar", "تحديث الحالة، مستحق اليوم", "تحديث الحالة، متأخر")]
    public void A_Status_update_owed_today_or_late_opens_the_composer(string code, string due, string late)
    {
        UseLanguage(code);
        Server.Answer<IMyWorkService, TodayView>(service => service.GetTodayAsync(default), new TodayView([], [], [],
            [new TodayStatusUpdate(21, "Spring release", TODAY.AddDays(-7), IsLate: true), new TodayStatusUpdate(22, "Flyers", TODAY, IsLate: false)]));

        IRenderedComponent<Home> home = Render<Home>();

        Assert.Equal(["today-status-21", "today-status-22"], home.FindAll("#today-list > li").Select(item => item.Id));
        Assert.Contains(late, home.Find("#today-status-21").TextContent);
        Assert.NotEmpty(home.FindAll("#today-status-21 .due-when .text-error"));
        Assert.Contains(due, home.Find("#today-status-22").TextContent);
        Assert.Empty(home.FindAll("#today-status-22 .text-error"));
        Assert.Equal(ProjectLink.NewStatusUpdatePathOf(22), home.Find("#today-status-22 a").GetAttribute("href"));
        AssertFitsAPhone(home);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void Today_shows_visible_action_kind_cues_for_every_row_while_Up_next_keeps_regular_tasks_quiet(string code)
    {
        UseLanguage(code);
        Server.Answer<IMyWorkService, TodayView>(service => service.GetTodayAsync(default), new TodayView(
            [new TodayTask(11, "Rig the cape", TODAY.AddDays(-1), true), new TodayTask(15, "Ship release", TODAY, false)],
            [
                new TodayAnswer(new OwedOnTask(16, "Review layout", new OwedOfKind(OwedKind.Review, 1, TODAY)), false),
                new TodayAnswer(new OwedOnTask(12, "Pick a palette", new OwedOfKind(OwedKind.Decision, 1, TODAY)), false),
                new TodayAnswer(new OwedOnTask(17, "Answer scope", new OwedOfKind(OwedKind.WizardRound, 1, null)), false),
                new TodayAnswer(new OwedOnTask(18, "Reroute review", new OwedOfKind(OwedKind.StalledAsk, 1, TODAY)), false),
            ],
            [new TodayIntakeItem(13, "A new prop", 4, "Props")],
            [new TodayStatusUpdate(21, "Spring release", TODAY.AddDays(-2), IsLate: true)]));
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default),
            MyTaskLists.Of(new MyTaskRow(new TaskRow(30, "Later work", WorkStatus.ToDo, 0, DueDate: TODAY.AddDays(4)), 1, true)));

        IRenderedComponent<Home> home = Render<Home>();

        Assert.Contains("is-wide", home.Find("#widget-todaystrip").ClassList);
        Assert.DoesNotContain("sr-only", home.Find("#today-task-11 .home-cue").ClassList);
        Assert.Contains("is-task", home.Find("#today-task-11 .home-cue").ClassList);
        Assert.Contains("is-late", home.Find("#today-task-11 .home-cue").ClassList);
        Assert.DoesNotContain("sr-only", home.Find("#today-task-15 .home-cue").ClassList);
        Assert.Contains("is-task", home.Find("#today-task-15 .home-cue").ClassList);
        Assert.DoesNotContain("is-late", home.Find("#today-task-15 .home-cue").ClassList);
        Assert.Contains("is-review", home.Find("#today-review-16 .home-cue").ClassList);
        Assert.Contains("is-decision", home.Find("#today-decision-12 .home-cue").ClassList);
        Assert.Contains("is-wizardround", home.Find("#today-wizardround-17 .home-cue").ClassList);
        Assert.Contains("is-stalledask", home.Find("#today-stalledask-18 .home-cue").ClassList);
        Assert.Contains("is-intake", home.Find("#today-intake-13 .home-cue").ClassList);
        Assert.Contains("is-late", home.Find("#today-intake-13 .home-cue").ClassList);
        Assert.Contains("is-statusupdate", home.Find("#today-status-21 .home-cue").ClassList);
        Assert.Contains("is-late", home.Find("#today-status-21 .home-cue").ClassList);
        Assert.Contains("sr-only", home.Find("#next-task-30 .home-cue").ClassList);
        Assert.NotNull(home.Find(".home > .page-head > .page-head-text > .page-facts > #home-date"));
        AssertFitsAPhone(home);
    }
}
