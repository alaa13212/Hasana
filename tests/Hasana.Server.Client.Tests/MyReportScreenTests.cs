using System.Globalization;
using Bunit;
using Hasana.Application.Refusals;
using Hasana.Application.Reports;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class MyReportScreenTests : LocalisedContextBase
{
    private static readonly ReportDates DATES = new(new DateOnly(2026, 9, 9), new DateOnly(2026, 12, 8));

    private static readonly ReviewFigures NOW = new() { Asked = 15, Late = 3, TypicalAnswer = TimeSpan.FromHours(4), TypicalDaysLate = 1.5, Waiting = 2, WaitingLate = 1 };

    private static readonly ReviewFigures BEFORE = new() { Asked = 12, Late = 3, TypicalAnswer = TimeSpan.FromHours(36), TypicalDaysLate = 1, Waiting = 2, WaitingLate = 0 };

    private readonly List<ReportQuery> _asked = [];

    public MyReportScreenTests()
    {
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero)));
        Answer(NOW, BEFORE);
    }

    [Theory]
    [InlineData("en", "My report", "Reviews asked of me", new[]
    {
        "Asked|15|3 more than the 12 before",
        "Late|20%|3 of 15|5 points less than the 25% before",
        "Typical time to answer|4 h|Half took less, days off left out|1.3 days less than the 1.5 days before",
        "Typically late by|1.5 working days|0.5 working days more than the 1 working day before",
        "Waiting now|2|1 late, 1 more than the 0 before|Same as before",
    })]
    [InlineData("ar", "تقريري", "مراجعات طُلبت مني", new[]
    {
        "طُلبت|15|أكثر بمقدار 3 عن 12 سابقًا",
        "متأخرة|20%|3 من 15|أقل بمقدار 5 نقاط عن 25% سابقًا",
        "الوقت المعتاد للرد|4 ساعات|نصفها أسرع من ذلك، دون أيام العطلة|أقل بمقدار 1.3 يوم عن 1.5 يوم سابقًا",
        "التأخر المعتاد|1.5 يوم عمل|أكثر بمقدار 0.5 يوم عمل عن يوم عمل واحد سابقًا",
        "بالانتظار الآن|2|المتأخر منها: 1، أكثر بمقدار 1 عن 0 سابقًا|كالفترة السابقة",
    })]
    public void Each_figure_stands_with_its_change_from_the_period_before(string code, string title, string heading, string[] figures)
    {
        UseLanguage(code);

        IRenderedComponent<MyReportPage> page = RenderPage();

        Assert.Equal(title, page.Find("h1").TextContent.Trim());
        Assert.Equal(heading, page.Find("#report-reviews h2").TextContent.Trim());
        Assert.Equal(figures, page.FindAll(".report-figure").Select(figure => string.Join('|', figure.QuerySelectorAll("dt, dd").Select(part => Plain(part.TextContent)))));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_change_for_the_better_and_for_the_worse_look_apart_and_more_reviews_are_neither()
    {
        UseLanguage("en");

        IRenderedComponent<MyReportPage> page = RenderPage();

        Assert.Equal(["report-late", "report-answer"], page.FindAll(".report-figure:has(.is-better)").Select(figure => figure.Id));
        Assert.Equal(["report-late-by"], page.FindAll(".report-figure:has(.is-worse)").Select(figure => figure.Id));
        Assert.Equal(["report-asked", "report-late", "report-answer", "report-late-by"], page.FindAll(".report-figure:has(.report-change svg)").Select(figure => figure.Id));
    }

    [Fact]
    public void A_change_is_the_difference_between_the_figures_as_they_are_shown()
    {
        UseLanguage("en");
        Answer(NOW with { Asked = 8, TypicalAnswer = TimeSpan.FromHours(8.6) }, BEFORE with { TypicalAnswer = TimeSpan.FromHours(14.4) });

        IRenderedComponent<MyReportPage> page = RenderPage();

        Assert.Equal("5 h less than the 14 h before", Plain(page.Find("#report-answer .report-change").TextContent));
        Assert.Equal("13 points more than the 25% before", Plain(page.Find("#report-late .report-change").TextContent));
    }

    [Theory]
    [InlineData("en", new[] { "2 points less than the 22% before", "2 h more than the 2 h before", "2 working days more than the 2 working days before" })]
    [InlineData("ar", new[] { "أقل بمقدار نقطتين عن 22% سابقًا", "أكثر بمقدار ساعتين عن ساعتين سابقًا", "أكثر بمقدار يومي عمل عن يومي عمل سابقًا" })]
    public void Two_of_anything_is_inflected_inside_a_change(string code, string[] changes)
    {
        UseLanguage(code);
        Answer(NOW with { Asked = 10, Late = 2, TypicalDaysLate = 4 }, BEFORE with { Asked = 50, Late = 11, TypicalAnswer = TimeSpan.FromHours(2), TypicalDaysLate = 2 });

        IRenderedComponent<MyReportPage> page = RenderPage();

        Assert.Equal(changes, ChangesOf(page, "report-late", "report-answer", "report-late-by"));
    }

    [Theory]
    [InlineData("en", "2 days more than the 2 days before")]
    [InlineData("ar", "أكثر بمقدار يومين عن يومين سابقًا")]
    public void Two_days_are_inflected_inside_a_change(string code, string change)
    {
        UseLanguage(code);
        Answer(NOW with { TypicalAnswer = TimeSpan.FromDays(4) }, BEFORE with { TypicalAnswer = TimeSpan.FromDays(2) });

        IRenderedComponent<MyReportPage> page = RenderPage();

        Assert.Equal([change], ChangesOf(page, "report-answer"));
    }

    [Theory]
    [InlineData("en", 20, 240, "Less than 1 h", "Down from 4 h before")]
    [InlineData("en", 240, 59, "4 h", "Up from less than 1 h before")]
    [InlineData("en", 20, 40, "Less than 1 h", "Same as before")]
    [InlineData("en", 60, 120, "1 h", "1 h less than the 2 h before")]
    [InlineData("ar", 20, 120, "أقل من ساعة", "انخفض من ساعتين سابقًا")]
    [InlineData("ar", 240, 59, "4 ساعات", "ارتفع من أقل من ساعة سابقًا")]
    public void A_time_under_an_hour_says_so_and_no_difference_is_made_up_from_it(string code, int minutes, int minutesBefore, string value, string change)
    {
        UseLanguage(code);
        Answer(NOW with { TypicalAnswer = TimeSpan.FromMinutes(minutes) }, BEFORE with { TypicalAnswer = TimeSpan.FromMinutes(minutesBefore) });

        IRenderedComponent<MyReportPage> page = RenderPage();

        Assert.Equal(value, Plain(page.Find("#report-answer .report-value").TextContent));
        Assert.Equal([change], ChangesOf(page, "report-answer"));
    }

    [Theory]
    [InlineData(0, 0, 3, "0 late, 3 less than the 3 before")]
    [InlineData(4, 2, 2, "2 late, same as before")]
    [InlineData(0, 0, 0, null)]
    public void How_many_of_the_waiting_are_late_stands_with_its_change(int waiting, int late, int lateBefore, string? detail)
    {
        UseLanguage("en");
        Answer(NOW with { Waiting = waiting, WaitingLate = late }, BEFORE with { Waiting = 5, WaitingLate = lateBefore });

        IRenderedComponent<MyReportPage> page = RenderPage();

        Assert.Equal(detail, page.FindAll("#report-waiting .report-detail").Select(line => Plain(line.TextContent)).SingleOrDefault());
    }

    [Theory]
    [InlineData("en", "1 – 30 Jun 2024, compared with 2 – 31 May 2024")]
    [InlineData("ar", "1 – 30 يونيو 2024، مقارنةً بـ 2 – 31 مايو 2024")]
    public void A_period_in_an_earlier_year_says_its_year(string code, string dates)
    {
        UseLanguage(code);
        Answer(DefaultServerAnswers.EMPTY_REPORT with { Dates = new ReportDates(new DateOnly(2024, 6, 1), new DateOnly(2024, 6, 30)), Reviews = NOW, ReviewsBefore = BEFORE, Points = [new ReportPoint(DATES, new CycleFigures(), NOW)] });

        IRenderedComponent<MyReportPage> page = RenderPage("?period=own&from=2024-06-01&to=2024-06-30");

        page.WaitForAssertion(() => Assert.Equal(dates, Plain(page.Find("#report-dates").TextContent)));
    }

    [Theory]
    [InlineData("en", "9 Sep – 8 Dec, compared with 10 Jun – 8 Sep", new[] { "Last 4 weeks", "Last 3 months", "Last 6 months", "Last 12 months", "Custom dates" })]
    [InlineData("ar", "9 سبتمبر – 8 ديسمبر، مقارنةً بـ 10 يونيو – 8 سبتمبر", new[] { "آخر 4 أسابيع", "آخر 3 أشهر", "آخر 6 أشهر", "آخر 12 شهرًا", "تواريخ محددة" })]
    public void It_starts_on_three_months_and_names_both_periods(string code, string dates, string[] periods)
    {
        UseLanguage(code);

        IRenderedComponent<MyReportPage> page = RenderPage();

        Assert.Equal(ReportPeriod.ThreeMonths, Assert.Single(_asked).Period);
        Assert.True(page.Find("#report-period-ThreeMonths").HasAttribute("checked"));
        Assert.Equal(periods, page.FindAll("#report-period input").Select(period => period.GetAttribute("aria-label")));
        page.WaitForAssertion(() => Assert.Equal(dates, Plain(page.Find("#report-dates").TextContent)));
    }

    [Theory]
    [InlineData("?period=4w", ReportPeriod.FourWeeks, null, null)]
    [InlineData("?period=6m", ReportPeriod.SixMonths, null, null)]
    [InlineData("?period=12m", ReportPeriod.TwelveMonths, null, null)]
    [InlineData("?period=own&from=2026-10-01&to=2026-10-31", ReportPeriod.OwnDates, "2026-10-01", "2026-10-31")]
    [InlineData("?period=nonsense", ReportPeriod.ThreeMonths, null, null)]
    public void The_address_says_which_period_is_shown(string query, ReportPeriod period, string? from, string? to)
    {
        UseLanguage("en");

        RenderPage(query);

        ReportQuery asked = Assert.Single(_asked);
        Assert.Equal((period, from, to), (asked.Period, asked.From?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), asked.To?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void Picking_a_period_puts_it_in_the_address_and_own_dates_start_as_those_shown()
    {
        UseLanguage("en");
        IRenderedComponent<MyReportPage> page = RenderPage();
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

        page.Find("#report-period-FourWeeks").Change(true);
        string weeks = navigation.Uri;
        page.Find("#report-period-OwnDates").Change(true);
        string own = navigation.Uri;
        page.Find("#report-period-ThreeMonths").Change(true);

        Assert.EndsWith("/reports/me?period=4w", weeks);
        Assert.EndsWith("/reports/me?period=own&from=2026-09-09&to=2026-12-08", own);
        Assert.EndsWith("/reports/me", navigation.Uri);
    }

    [Theory]
    [InlineData("en", "Nothing to compare with before", "2 more than the 0 before", "None", "0%")]
    [InlineData("ar", "لا شيء للمقارنة قبلها", "أكثر بمقدار 2 عن 0 سابقًا", "لا يوجد", "0%")]
    public void With_nothing_asked_before_counts_change_from_0_and_what_could_not_be_measured_is_not_compared(string code, string nothing, string more, string none, string noShare)
    {
        UseLanguage(code);
        Answer(new ReviewFigures { Asked = 2, Waiting = 2 }, new ReviewFigures());

        IRenderedComponent<MyReportPage> page = RenderPage();

        Assert.Equal([more, nothing, nothing, nothing, more], page.FindAll(".report-change").Select(change => Plain(change.TextContent)));
        Assert.Equal(["2", noShare, none, none, "2"], page.FindAll(".report-value").Select(value => Plain(value.TextContent)));
    }

    [Theory]
    [InlineData("en", "No review or decision reached you in this period or the one before it. A longer period may show some.")]
    [InlineData("ar", "لم تصلك أي مراجعة أو قرار في هذه الفترة ولا في التي قبلها. قد تُظهر فترة أطول بعضها.")]
    public void Someone_nobody_asked_reads_that_instead_of_zeros(string code, string message)
    {
        UseLanguage(code);
        Answer(new ReviewFigures(), new ReviewFigures());

        IRenderedComponent<MyReportPage> page = RenderPage();

        Assert.Equal(message, page.Find("#report-reviews-empty").TextContent.Trim());
        Assert.Empty(page.FindAll(".report-figure"));
    }

    [Theory]
    [InlineData("en", "Pick a first and a last day, the first no later than the last and at most ten years apart.")]
    [InlineData("ar", "اختر يومًا أول ويومًا أخيرًا، على ألا يأتي الأول بعد الأخير وألا يفصل بينهما أكثر من عشر سنوات.")]
    public void Dates_out_of_order_are_told_why_and_the_period_can_still_be_changed(string code, string message)
    {
        UseLanguage(code);
        Server.Refuse<IReportService>(service => service.GetMineAsync(default!, default), Refusal.InvalidReportPeriod);

        IRenderedComponent<MyReportPage> page = RenderPage("?period=own&from=2026-10-31&to=2026-10-01");

        Assert.Equal(message, page.Find("[role=alert]").TextContent.Trim());
        Assert.NotNull(page.Find("#report-period"));
        Assert.Empty(page.FindAll(".report-figure"));
    }

    [Theory]
    [InlineData("en", "Reports", "Cycle time of my tasks", "Tasks that were yours when they were completed in this period. Only you see these numbers.", "Cycle time, in days", new[] { "Completed tasks", "Typical cycle time", "Waiting for reviews", "Typical wait in Intake" })]
    [InlineData("ar", "التقارير", "زمن إنجاز مهامي", "المهام التي كانت لديك عند اكتمالها في هذه الفترة. لا يرى هذه الأرقام أحد سواك.", "زمن الإنجاز بالأيام", new[] { "المهام المكتملة", "زمن الإنجاز المعتاد", "بانتظار المراجعة", "الانتظار المعتاد في طلبات الفريق" })]
    public void The_Cycle_time_of_the_reader_s_own_tasks_stands_below_their_reviews(string code, string crumb, string heading, string hint, string chart, string[] names)
    {
        UseLanguage(code);
        CycleFigures took = new() { Completed = 5, Typical = TimeSpan.FromDays(3), Longest = TimeSpan.FromDays(4), ReviewShare = 0.25 };
        Answer(DefaultServerAnswers.EMPTY_REPORT with { Dates = DATES, Tasks = took, Reviews = NOW, ReviewsBefore = BEFORE, LeftOut = 2, Points = [new ReportPoint(DATES, took, NOW)] });

        IRenderedComponent<MyReportPage> page = RenderPage();

        Assert.Equal((crumb, "/reports"), (page.Find(".breadcrumbs a").TextContent.Trim(), page.Find(".breadcrumbs a").GetAttribute("href")));
        Assert.Equal((heading, hint), (page.Find("#report-reviews ~ #report-tasks h2").TextContent, page.Find("#report-tasks .section-hint").TextContent));
        Assert.Equal(names, page.FindAll("#report-tasks .report-figure dt").Select(name => name.TextContent.Trim()));
        Assert.Equal([chart], page.FindAll("#report-tasks .report-chart h2").Select(title => title.TextContent));
        Assert.NotNull(page.Find("#report-tasks #report-left-out"));
        Assert.Single(page.FindAll("#report-late"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Reviews asked", "15", "3 (20%)")]
    [InlineData("ar", "المراجعات المطلوبة", "15", "3 (20%)")]
    public void The_reviews_asked_over_the_period_are_drawn_below_their_figures(string code, string heading, string asked, string late)
    {
        UseLanguage(code);

        IRenderedComponent<MyReportPage> page = RenderPage();

        Assert.Equal(heading, page.Find("#report-reviews .report-figures ~ .report-charts h2").TextContent);
        Assert.Equal([asked, late], page.FindAll("#report-reviews-chart tbody td").Select(cell => Plain(cell.TextContent)));
        AssertFitsAPhone(page);
    }

    private static string Plain(string text) => text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty).Replace("\u200e", string.Empty).Replace("\u200f", string.Empty).Replace("\u061c", string.Empty).Replace('\u00a0', ' ').Trim();

    /// <summary>The change lines of the figures with <paramref name="ids" />.</summary>
    private static IEnumerable<string> ChangesOf(IRenderedComponent<MyReportPage> page, params string[] ids) => ids.Select(id => Plain(page.Find($"#{id} .report-change").TextContent));

    private void Answer(ReviewFigures now, ReviewFigures before) => Answer(DefaultServerAnswers.EMPTY_REPORT with { Dates = DATES, Reviews = now, ReviewsBefore = before, Points = [new ReportPoint(DATES, new CycleFigures(), now)] });

    private void Answer(WorkReport report) =>
        Server.Answer<IReportService, ReportQuery, WorkReport>(service => service.GetMineAsync(default!, default), query =>
        {
            _asked.Add(query);
            return report;
        });

    private IRenderedComponent<MyReportPage> RenderPage(string query = "")
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(MyReportPage.ROUTE + query);
        IRenderedComponent<MyReportPage> page = Render<MyReportPage>();
        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".skeleton")));
        return page;
    }
}
