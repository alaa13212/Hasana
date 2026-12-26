using Bunit;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reports;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class ProjectReportScreenTests : LocalisedContextBase
{
    private static readonly ReportDates DATES = new(new DateOnly(2026, 11, 11), new DateOnly(2026, 12, 8));

    private static readonly CycleFigures TASKS = new()
    {
        Completed = 12,
        Typical = TimeSpan.FromDays(3),
        SlowestTenth = TimeSpan.FromDays(11),
        Longest = TimeSpan.FromDays(14),
        ReviewShare = 0.25,
        TypicalIntakeWait = TimeSpan.FromHours(6),
    };

    private static readonly CycleFigures TASKS_BEFORE = new()
    {
        Completed = 10,
        Typical = TimeSpan.FromDays(4),
        SlowestTenth = TimeSpan.FromDays(9),
        Longest = TimeSpan.FromDays(9),
        ReviewShare = 0.2,
        TypicalIntakeWait = TimeSpan.FromHours(6),
    };

    private static readonly ReviewFigures REVIEWS = new() { Asked = 15, Late = 3 };

    private static readonly ReviewFigures REVIEWS_BEFORE = new() { Asked = 12, Late = 3 };

    private static readonly WorkReport REPORT = new(DATES, TASKS, TASKS_BEFORE, REVIEWS, REVIEWS_BEFORE)
    {
        LeftOut = 4,
        Points =
        [
            Point((new DateOnly(2026, 11, 11), 4, Took(6, 2), new ReviewFigures { Asked = 5, Late = 1 })),
            Point((new DateOnly(2026, 11, 15), 7, Took(5, 4), new ReviewFigures { Asked = 10, Late = 2 })),
            Point((new DateOnly(2026, 11, 22), 7, new CycleFigures(), new ReviewFigures())),
            Point((new DateOnly(2026, 11, 29), 7, Took(1, 1), new ReviewFigures())),
            Point((new DateOnly(2026, 12, 6), 3, new CycleFigures(), new ReviewFigures())),
        ],
        Breakdown = null,
        Awaited = null,
        Given = null,
    };

    public ProjectReportScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero)));
        Answer(REPORT);
    }

    [Theory]
    [InlineData("en", "Report", "Completed tasks left out: 4. Hasana does not know when they started: they were never assigned, or came from Asana already assigned.", new[]
    {
        "Completed tasks|12|2 more than the 10 before",
        "Typical cycle time|3 days|One in ten took more than 11 days|1 day less than the 4 days before",
        "Waiting for reviews|25%|Working time Review wait|5 points more than the 20% before",
        "Late reviews|20%|3 of 15|5 points less than the 25% before",
        "Typical wait in Intake|6 h|Not part of cycle time|Same as before",
    })]
    [InlineData("ar", "التقرير", "مهام مكتملة مستبعدة: 4. لا يعرف Hasana متى بدأت: لم تُسند لأحد، أو جاءت من Asana مُسندة.", new[]
    {
        "المهام المكتملة|12|أكثر بمقدار 2 عن 10 سابقًا",
        "زمن الإنجاز المعتاد|3 أيام|واحدة من كل عشر استغرقت أكثر من 11 يومًا|أقل بمقدار يوم واحد عن 4 أيام سابقًا",
        "بانتظار المراجعة|25%|وقت العمل انتظار المراجعة|أكثر بمقدار 5 نقاط عن 20% سابقًا",
        "مراجعات متأخرة|20%|3 من 15|أقل بمقدار 5 نقاط عن 25% سابقًا",
        "الانتظار المعتاد في طلبات الفريق|6 ساعات|ليس جزءًا من زمن الإنجاز|كالفترة السابقة",
    })]
    public void The_last_tab_shows_five_figures_with_their_changes_and_how_many_tasks_are_left_out(string code, string tab, string leftOut, string[] figures)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal((tab, "view-report", "true"), (page.Find("#view-report").TextContent.Trim(), page.FindAll("#view-tabs [role=tab]")[^1].Id, page.Find("#view-report").GetAttribute("aria-selected")));
        Assert.Equal(figures, page.FindAll(".report-figure").Select(figure => string.Join('|', figure.QuerySelectorAll("dt, dd").Select(part => Plain(part.TextContent)))));
        Assert.Equal(leftOut, page.Find("#report-left-out").TextContent);
        Assert.Equal(["report-cycle", "report-late"], page.FindAll(".report-figure:has(.is-better svg)").Select(figure => figure.Id));
        Assert.Equal(["report-review-wait"], page.FindAll(".report-figure:has(.is-worse svg)").Select(figure => figure.Id));
        Assert.Equal("--share: 25%", page.Find(".report-split-review").GetAttribute("style"));
        Assert.Empty(page.FindAll("#filter-menu, #task-list, #view-menu"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Cycle time, in days", "Reviews asked", new[] { "11 Nov", "15 Nov", "22 Nov", "29 Nov", "6 Dec" }, new[] { "15 – 21 Nov", "Completed tasks: 5", "Typical: 4 days" }, "ltr",
        new[] { "Period|Completed tasks|Typical|One in ten over", "11 – 14 Nov|6|2 days|–", "15 – 21 Nov|5|4 days|–", "22 – 28 Nov|0|–|–", "29 Nov – 5 Dec|1|1 day|–", "6 – 8 Dec|0|–|–" },
        new[] { "Period|Asked|Late", "11 – 14 Nov|5|1 (20%)", "15 – 21 Nov|10|2 (20%)", "22 – 28 Nov|0|0", "29 Nov – 5 Dec|0|0", "6 – 8 Dec|0|0" })]
    [InlineData("ar", "زمن الإنجاز بالأيام", "المراجعات المطلوبة", new[] { "11 نوفمبر", "15 نوفمبر", "22 نوفمبر", "29 نوفمبر", "6 ديسمبر" }, new[] { "15 – 21 نوفمبر", "المهام المكتملة: 5", "المعتاد: 4 أيام" }, "rtl",
        new[] { "الفترة|المهام المكتملة|المعتاد|واحدة من عشر فوق", "11 – 14 نوفمبر|6|يومان|–", "15 – 21 نوفمبر|5|4 أيام|–", "22 – 28 نوفمبر|0|–|–", "29 نوفمبر – 5 ديسمبر|1|يوم واحد|–", "6 – 8 ديسمبر|0|–|–" },
        new[] { "الفترة|طُلبت|متأخرة", "11 – 14 نوفمبر|5|1 (20%)", "15 – 21 نوفمبر|10|2 (20%)", "22 – 28 نوفمبر|0|0", "29 نوفمبر – 5 ديسمبر|0|0", "6 – 8 ديسمبر|0|0" })]
    public void Both_charts_run_left_to_right_name_their_weeks_and_read_as_tables(
        string code, string cycle, string reviews, string[] labels, string[] facts, string direction, string[] cycleTable, string[] reviewTable)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = Show();

        page.WaitForAssertion(() => Assert.Equal(cycleTable, TableOf(page, "report-cycle-chart")));
        Assert.Equal([cycle, reviews], page.FindAll(".report-chart h2").Select(heading => heading.TextContent));
        Assert.All(page.FindAll(".chart"), chart => Assert.Equal("ltr", chart.GetAttribute("dir")));
        Assert.Equal(labels, page.FindAll("#report-cycle-chart .chart-label").Select(label => label.TextContent));
        Assert.Equal(facts, page.FindAll("#report-cycle-chart .chart-column")[1].QuerySelectorAll(".chart-fact").Select(fact => Plain(fact.TextContent)));
        Assert.All(page.FindAll(".chart-tip, .chart-label"), text => Assert.Equal((null, direction), (text.GetAttribute("dir"), text.FirstElementChild!.GetAttribute("dir"))));
        Assert.Equal(reviewTable, TableOf(page, "report-reviews-chart"));
    }

    [Fact]
    public void A_point_from_fewer_than_five_tasks_is_hollow_and_the_line_breaks_where_nothing_was_completed()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(["--share: 50%", "--share: 100%", "--share: 25%"], page.FindAll(".chart-dot").Select(dot => dot.GetAttribute("style")));
        Assert.Equal([false, false, true], page.FindAll(".chart-dot").Select(dot => dot.ClassList.Contains("is-hollow")));
        Assert.Equal(["1,50 3,0", "7,75"], page.FindAll(".chart-trend polyline").Select(line => line.GetAttribute("points")));
        Assert.Equal("Fewer than 5 tasks", page.Find("#report-cycle-chart .is-hollow").TextContent);
    }

    [Fact]
    public void Each_column_of_reviews_shows_its_late_part()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(["--share: 50%", "--share: 100%"], page.FindAll(".chart-bar").Select(bar => bar.GetAttribute("style")));
        Assert.Equal(["--share: 80%", "--share: 20%"], page.FindAll(".chart-bar")[1].QuerySelectorAll(".chart-part").Select(part => part.GetAttribute("style")));
        Assert.Equal("late", page.FindAll(".chart-bar")[1].LastElementChild!.ClassList.Single(name => name.StartsWith("is-", StringComparison.Ordinal))[3..]);
    }

    [Theory]
    [InlineData("en", "The longest took 14 days")]
    [InlineData("ar", "أطولها استغرقت 14 يومًا")]
    public void Below_ten_tasks_the_longest_stands_in_place_of_the_slowest_tenth(string code, string detail)
    {
        UseLanguage(code);
        Answer(REPORT with { Tasks = TASKS with { Completed = 9, SlowestTenth = null } });

        Assert.Equal(detail, Plain(Show().Find("#report-cycle .report-detail").TextContent));
    }

    [Theory]
    [InlineData("en", "No completed task counts in this period. A longer period may show some.")]
    [InlineData("ar", "لا توجد مهام مكتملة محسوبة في هذه الفترة. قد تُظهر فترة أطول بعضها.")]
    public void An_empty_period_says_so_and_keeps_the_figures_only_when_there_is_something_to_tell(string code, string message)
    {
        UseLanguage(code);
        Answer(REPORT with { Tasks = new CycleFigures() });
        IRenderedComponent<ProjectPage> some = Show();
        Answer(DefaultServerAnswers.EMPTY_REPORT with { Dates = DATES, Points = REPORT.Points });
        IRenderedComponent<ProjectPage> none = Show();

        Assert.Equal((message, 5), (some.Find("#report-empty").TextContent, some.FindAll(".report-figure").Count));
        Assert.Equal((message, 0, 0), (none.Find("#report-empty").TextContent, none.FindAll(".report-figure").Count, none.FindAll(".chart").Count));
        Assert.Empty(none.FindAll("#report-left-out"));
    }

    [Theory]
    [InlineData("en", "Cycle time, in hours", new[] { "Dec 2025", "Jan" })]
    [InlineData("ar", "زمن الإنجاز بالساعات", new[] { "ديسمبر 2025", "يناير" })]
    public void Months_are_named_and_times_under_a_day_are_marked_in_hours(string code, string heading, string[] labels)
    {
        UseLanguage(code);
        CycleFigures quick = new() { Completed = 6, Typical = TimeSpan.FromHours(8) };
        Answer(REPORT with
        {
            Points = [Point((new DateOnly(2025, 12, 1), 31, quick, REVIEWS)), Point((new DateOnly(2026, 1, 1), 31, quick, REVIEWS))],
        });

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(heading, page.Find("#report-cycle-chart h2").TextContent);
        Assert.Equal(labels, page.FindAll("#report-cycle-chart .chart-label").Select(label => label.TextContent));
        Assert.Equal(["0", "2", "4", "6", "8"], page.FindAll("#report-cycle-chart .chart-mark").Select(mark => mark.TextContent));
    }

    [Fact]
    public void Picking_a_period_stays_on_the_tab_and_asks_for_the_project_s_Report_over_it()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#report-period-FourWeeks").Change(true);

        string address = Services.GetRequiredService<NavigationManager>().Uri;
        Assert.EndsWith("?view=report&period=4w", address);
        page.WaitForAssertion(() => Assert.Equal([ReportPeriod.ThreeMonths, ReportPeriod.FourWeeks], Server.Sent<IReportService, ReportQuery>(service => service.GetProjectAsync(0, default!, default), 1).Select(query => query.Period)));
    }

    [Fact]
    public void A_Backlog_has_the_tab_last_too()
    {
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { Kind = ProjectKind.Backlog });

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal("view-report", page.FindAll("#view-tabs [role=tab]")[^1].Id);
        Assert.Equal(5, page.FindAll(".report-figure").Count);
    }

    [Theory]
    [InlineData("en", "Pick a first and a last day, the first no later than the last and at most ten years apart.")]
    [InlineData("ar", "اختر يومًا أول ويومًا أخيرًا، على ألا يأتي الأول بعد الأخير وألا يفصل بينهما أكثر من عشر سنوات.")]
    public void A_refused_period_says_why_and_can_still_be_changed(string code, string message)
    {
        UseLanguage(code);
        Server.Refuse<IReportService, WorkReport>(service => service.GetProjectAsync(0, default!, default), Refusal.InvalidReportPeriod);

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(message, page.Find("#project-report [role=alert]").TextContent.Trim());
        Assert.NotNull(page.Find("#report-period"));
        Assert.Empty(page.FindAll(".report-figure, #project-report .skeleton"));
    }

    private static ReportPoint Point((DateOnly From, int Days, CycleFigures Tasks, ReviewFigures Reviews) point) =>
        new(new ReportDates(point.From, point.From.AddDays(point.Days - 1)), point.Tasks, point.Reviews);

    private static CycleFigures Took(int completed, int days) => new() { Completed = completed, Typical = TimeSpan.FromDays(days), Longest = TimeSpan.FromDays(days) };

    private static string Plain(string text) =>
        string.Join(' ', new string(text.Where(letter => letter is not ('\u2068' or '\u2069' or '\u200e' or '\u200f' or '\u061c')).ToArray()).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The rows of a chart's table, headings first.</summary>
    private static IEnumerable<string> TableOf(IRenderedComponent<ProjectPage> page, string chartId) =>
        page.FindAll($"#{chartId} tr").Select(row => string.Join('|', row.Children.Select(cell => Plain(cell.TextContent))));

    private void Answer(WorkReport report) => Server.Answer<IReportService, WorkReport>(service => service.GetProjectAsync(0, default!, default), report);

    private IRenderedComponent<ProjectPage> Show()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.ReportPathOf(DefaultServerAnswers.LAUNCH));
        return Render<ProjectPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH));
    }
}
