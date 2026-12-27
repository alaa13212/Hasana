using System.Globalization;
using AngleSharp.Dom;
using Bunit;
using Hasana.Application.ActivityGrids;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Setup;
using Hasana.Domain.Calendar;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.ActivityGrids;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>The Activity grid of a project, a team and a portfolio, whose week starts on Sunday and whose today is Tuesday 8 December 2026.</summary>
public sealed class ActivityGridScreenTests : LocalisedContextBase
{
    private static readonly DateOnly TODAY = new(2026, 12, 8);
    private static readonly DateOnly MONDAY = TODAY.AddDays(-1);
    private static readonly ActorSummary MONA = new(8, "Mona Al-Saud", ActorKind.Person);
    private static readonly ActivityGridSubject SUBJECT = new(ActivityGridSubjectKind.Project, DefaultServerAnswers.LAUNCH);

    private static readonly IReadOnlyList<FinishedWorkCount> COUNTS =
    [
        new(MONDAY, FinishedWorkKind.TaskClosed, 2),
        new(MONDAY, FinishedWorkKind.StatusUpdatePosted, 1),
        new(MONDAY, null, 3),
        new(TODAY, FinishedWorkKind.MilestoneReached, 1),
    ];

    private readonly WorkingCalendar _calendar = new(new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh"), new FakeTimeProvider(DefaultServerAnswers.POSTED));

    public ActivityGridScreenTests() =>
        Server.Answer<IActivityGridService, ActivityGridQuery, ActivityGridView>(service => service.GetAsync(default!, default),
            query => ActivityGridView.Of(query.DatesOn(TODAY), new ActivityGridReadout(query.Year is null ? COUNTS : [], [2025, 2024])));

    [Theory]
    [InlineData("en", "Finished work", "Last 12 months: 7 finished", "Monday 7 December 2026: 6 finished (2 tasks closed, 1 status update posted, 3 private items)",
        "Tuesday 8 December 2026: 1 finished (1 milestone reached)", "Sunday 6 December 2026: nothing finished", "Less More")]
    [InlineData("ar", "العمل المنجز", "آخر 12 شهرًا: 7 أعمال منجزة", "الاثنين 7 ديسمبر 2026: 6 أعمال منجزة (مهمتان مغلقتان، تحديث حالة واحد، 3 عناصر خاصة)",
        "الثلاثاء 8 ديسمبر 2026: عمل منجز واحد (معلم محقَّق واحد)", "الأحد 6 ديسمبر 2026: لم يُنجز شيء", "أقل أكثر")]
    public void Each_square_says_its_date_total_and_split_to_a_screen_reader_and_under_the_grid_when_pointed_at_or_in_focus(
        string code, string heading, string period, string monday, string today, string sunday, string legend)
    {
        UseLanguage(code);
        IRenderedComponent<ActivityGrid> grid = Show();

        Assert.Equal(heading, grid.Find("h2").TextContent);
        Assert.Equal(period, Facts(grid));
        Assert.Equal([sunday, monday, today], grid.FindAll("button.activity-day").TakeLast(3).Select(day => Plain(day.GetAttribute("aria-label")!)));
        Assert.Equal(["1", "3"], grid.FindAll("button[data-shade]").Select(day => day.GetAttribute("data-shade")).Order());
        Assert.Equal(legend, Flat(grid.Find(".activity-legend").TextContent).Trim());

        Square(grid, MONDAY).TriggerEvent("onpointerenter", new PointerEventArgs());
        Assert.Equal(monday, Facts(grid));
        grid.Find(".activity-squares").TriggerEvent("onpointerleave", new PointerEventArgs());
        Assert.Equal(period, Facts(grid));
        Square(grid, TODAY).Focus();
        Assert.Equal(today, Facts(grid));
        Square(grid, MONDAY).TriggerEvent("onpointerenter", new PointerEventArgs());
        Square(grid, TODAY).Focus();
        Assert.Equal(today, Facts(grid));
        Square(grid, MONDAY).TriggerEvent("onpointerenter", new PointerEventArgs());
        grid.Find(".activity-squares").TriggerEvent("onpointerleave", new PointerEventArgs());
        Assert.Equal(today, Facts(grid));
        Square(grid, TODAY).Blur();
        Assert.Equal(period, Facts(grid));
    }

    [Theory]
    [InlineData("en", new[] { "Dec", "Jan", "Feb" }, "Mon")]
    [InlineData("ar", new[] { "ديسمبر", "يناير", "فبراير" }, "الاثنين")]
    public void The_weeks_run_left_to_right_from_the_first_working_day_and_open_on_today_with_days_off_marked(string code, string[] names, string monday)
    {
        UseLanguage(code);
        IRenderedComponent<ActivityGrid> grid = Show();

        Assert.Equal(("rtl", "ltr"), (grid.Find(".activity-scroll").GetAttribute("dir"), grid.Find(".activity-squares").GetAttribute("dir")));
        Assert.Equal(("--weeks: 53", "--days: 2"), (grid.Find(".activity-squares").GetAttribute("style"), grid.Find(".activity-gap").GetAttribute("style")));
        Assert.Equal(365, grid.FindAll("button.activity-day").Count);
        Assert.Equal([5, 6], grid.FindAll("button.is-day-off").Select(DayOf).Select(day => (int)day.DayOfWeek).Distinct().Order());
        Assert.Equal(monday, grid.FindAll(".activity-weekday")[1].TextContent);
        List<string> months = grid.FindAll(".activity-month").Select(month => month.TextContent).ToList();
        Assert.Equal([0, 3, 8], names.Select(name => months.IndexOf(name)));
        Assert.Equal(12, months.Count(month => month.Length > 0));
        AssertFitsAPhone(grid);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void One_square_takes_the_Tab_key_and_the_arrow_keys_move_from_day_to_day_as_the_squares_stand(string code)
    {
        UseLanguage(code);
        IRenderedComponent<ActivityGrid> grid = Show();
        Assert.Equal(TODAY, DayOf(TabStop(grid)));

        Assert.Equal(TODAY, Press(grid, "ArrowDown"));
        Assert.Equal(TODAY, Press(grid, "ArrowRight"));
        Assert.Equal(MONDAY, Press(grid, "ArrowUp"));
        Assert.Equal(MONDAY.AddDays(-7), Press(grid, "ArrowLeft"));
        Assert.Equal(TODAY.AddDays(-7), Press(grid, "ArrowDown"));
        Assert.Equal(TODAY, Press(grid, "ArrowRight"));
    }

    [Theory]
    [InlineData("en", "Monday 7 December 2026", "3 private items", new[]
    {
        "Mona Al-Saud closed Set up the rig as Approved", "Mona Al-Saud closed Elsewhere as Done", "Mona Al-Saud reached the milestone Alpha",
        "Mona Al-Saud posted the status update “Week 1” in Launch", "Mona Al-Saud completed the project Launch", "Mona Al-Saud reopened the project Launch",
    })]
    [InlineData("ar", "الاثنين 7 ديسمبر 2026", "3 عناصر خاصة", new[]
    {
        "Mona Al-Saud أغلق Set up the rig بالحالة «معتمدة»", "Mona Al-Saud أغلق Elsewhere بالحالة «تم»", "Mona Al-Saud حقّق المعلم Alpha",
        "Mona Al-Saud نشر تحديث الحالة «Week 1» في Launch", "Mona Al-Saud أكمل المشروع Launch", "Mona Al-Saud أعاد فتح المشروع Launch",
    })]
    public void A_day_opens_what_was_finished_on_it_with_private_work_a_number_and_shows_all_when_asked(string code, string heading, string hidden, string[] sentences)
    {
        UseLanguage(code);
        FinishedWorkView[] items =
        [
            Item(FinishedWorkKind.TaskClosed, "Set up the rig") with { Status = WorkStatus.Approved, Path = "/projects/1?task=21" },
            Item(FinishedWorkKind.TaskClosed, "Elsewhere") with { Status = WorkStatus.Done },
            Item(FinishedWorkKind.MilestoneReached, "Alpha"),
            Item(FinishedWorkKind.StatusUpdatePosted, "Launch") with { UpdateTitle = "Week 1" },
            Item(FinishedWorkKind.ProjectCompleted, "Launch"),
            Item(FinishedWorkKind.ProjectReopened, "Launch"),
        ];
        Server.Answer<IActivityGridService, ActivityGridDayQuery, ActivityGridDayView>(service => service.GetDayAsync(default!, default),
            query => new ActivityGridDayView(query.IsWhole ? items : items[..1], !query.IsWhole, 3));
        IRenderedComponent<ActivityGrid> grid = Show();

        Square(grid, MONDAY).Click();

        Assert.Equal((heading, sentences[0], hidden), (grid.Find("h3").TextContent, Assert.Single(Sentences(grid)), grid.Find("#activity-grid-private").TextContent.Trim()));
        Assert.Equal("true", Square(grid, MONDAY).GetAttribute("aria-expanded"));
        Assert.Equal("/projects/1?task=21", grid.Find("#activity-grid-items a:not([href^='/people'])").GetAttribute("href"));
        grid.Find("#activity-grid-day-all").Click();
        Assert.Equal(sentences, Sentences(grid));
        Assert.Single(grid.FindAll("#activity-grid-items a:not([href^='/people'])"));
        Assert.Empty(grid.FindAll("#activity-grid-day-all"));
        Assert.Equal([(SUBJECT, MONDAY, false), (SUBJECT, MONDAY, true)],
            Server.Sent<IActivityGridService, ActivityGridDayQuery>(service => service.GetDayAsync(default!, default)).Select(query => (query.Subject, query.Day, query.IsWhole)));
    }

    [Theory]
    [InlineData("en", "Nothing was finished on this day.")]
    [InlineData("ar", "لم يُنجز شيء في هذا اليوم.")]
    public void A_quiet_day_says_so_and_a_list_closes_by_its_square_or_its_button(string code, string message)
    {
        UseLanguage(code);
        Server.Answer<IActivityGridService, ActivityGridDayView>(service => service.GetDayAsync(default!, default), new ActivityGridDayView([], false, 0));
        IRenderedComponent<ActivityGrid> grid = Show();

        Square(grid, MONDAY).Click();
        Assert.Contains(message, grid.Find("#activity-grid-day").TextContent);
        Square(grid, MONDAY).Click();
        Assert.Empty(grid.FindAll("#activity-grid-day"));
        Square(grid, MONDAY).Click();
        grid.Find("#activity-grid-day-close").Click();

        Assert.Empty(grid.FindAll("#activity-grid-day"));
        Assert.Equal(MONDAY, DayOf(TabStop(grid)));
    }

    [Theory]
    [InlineData("en", "Last 12 months", "2025: nothing finished", "Finished work is not shown for that year or day. Pick another one.")]
    [InlineData("ar", "آخر 12 شهرًا", "2025: لم يُنجز شيء", "لا يُعرض العمل المنجز لتلك السنة أو ذلك اليوم. اختر غيره.")]
    public void Picking_an_earlier_year_shows_it_whole_and_closes_the_open_day(string code, string latest, string period, string refused)
    {
        UseLanguage(code);
        Server.Answer<IActivityGridService, ActivityGridDayView>(service => service.GetDayAsync(default!, default), new ActivityGridDayView([], false, 0));
        IRenderedComponent<ActivityGrid> grid = Show();
        Square(grid, MONDAY).Click();
        Assert.Equal([latest, "2025", "2024"], grid.FindAll("#activity-grid-period option").Select(option => option.TextContent));

        grid.Find("#activity-grid-period").Change("1");

        Assert.Equal(period, Facts(grid));
        Assert.Equal((new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31)), (DayOf(grid.Find("button.activity-day")), DayOf(TabStop(grid))));
        Assert.Empty(grid.FindAll("#activity-grid-day"));
        Server.Refuse<IActivityGridService, ActivityGridView>(service => service.GetAsync(default!, default), Refusal.InvalidActivityGrid);
        grid.Find("#activity-grid-period").Change("2");
        Assert.Equal(refused, grid.Find("[role=alert]").TextContent.Trim());
    }

    [Fact]
    public void A_project_s_Overview_a_team_s_page_and_a_portfolio_s_page_each_show_their_own_grid()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.OverviewPathOf(DefaultServerAnswers.LAUNCH));
        Render<ProjectPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH)).WaitForElement("#activity-grid .activity-squares");
        Render<TeamPage>(parameters => parameters.Add(page => page.TeamId, DefaultServerAnswers.CHARACTERS)).WaitForElement("#activity-grid .activity-squares");
        Render<PortfolioPage>(parameters => parameters.Add(page => page.PortfolioId, DefaultServerAnswers.ROADMAP)).WaitForElement("#activity-grid .activity-squares");

        Assert.Equal(
            [SUBJECT, new(ActivityGridSubjectKind.Team, DefaultServerAnswers.CHARACTERS), new(ActivityGridSubjectKind.Portfolio, DefaultServerAnswers.ROADMAP)],
            Server.Sent<IActivityGridService, ActivityGridQuery>(service => service.GetAsync(default!, default)).Select(query => query.Subject));
    }

    private static FinishedWorkView Item(FinishedWorkKind kind, string name) => new(kind, MONA, DefaultServerAnswers.POSTED.AddDays(-1), name);

    private static IElement Square(IRenderedComponent<ActivityGrid> grid, DateOnly day) => grid.Find($"[data-date='{day:yyyy-MM-dd}']");

    private static IElement TabStop(IRenderedComponent<ActivityGrid> grid) => Assert.Single(grid.FindAll("button.activity-day[tabindex='0']"));

    private static DateOnly DayOf(IElement square) => DateOnly.ParseExact(square.GetAttribute("data-date")!, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Presses <paramref name="key" /> in the grid and tells which day the Tab key reaches after it.</summary>
    private static DateOnly Press(IRenderedComponent<ActivityGrid> grid, string key)
    {
        grid.Find(".activity-squares").KeyDown(key);
        return DayOf(TabStop(grid));
    }

    private static string Facts(IRenderedComponent<ActivityGrid> grid) => Plain(grid.Find("#activity-grid-facts").TextContent);

    private static IEnumerable<string> Sentences(IRenderedComponent<ActivityGrid> grid) => grid.FindAll("#activity-grid-items .activity-text").Select(sentence => Flat(sentence.TextContent).Trim());

    /// <summary><paramref name="text" /> without the marks that isolate a text inside another.</summary>
    private static string Plain(string text) => text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty);

    private IRenderedComponent<ActivityGrid> Show() =>
        Render<ActivityGrid>(parameters => parameters.Add(grid => grid.Subject, SUBJECT).AddCascadingValue(_calendar));
}
