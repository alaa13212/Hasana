using System.Globalization;
using Bunit;
using Hasana.Application.Refusals;
using Hasana.Application.Reports;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class MyReportScreenTests : LocalisedContextBase
{
    private static readonly ReportDates DATES = new(new DateOnly(2026, 9, 9), new DateOnly(2026, 12, 8));

    private static readonly ReviewFigures NOW = new() { Asked = 15, Late = 3, TypicalAnswer = TimeSpan.FromHours(4), TypicalDaysLate = 1.5, Waiting = 2, WaitingLate = 1 };

    private static readonly ReviewFigures BEFORE = new() { Asked = 12, Late = 3, TypicalAnswer = TimeSpan.FromHours(36), TypicalDaysLate = 1, Waiting = 2, WaitingLate = 0 };

    private readonly List<ReportPeriodQuery> _asked = [];

    public MyReportScreenTests() => Answer(NOW, BEFORE);

    [Theory]
    [InlineData("en", "My report", "Reviews asked of me", new[]
    {
        "Asked|15|3 more than the 12 before",
        "Late|20%|3 of 15|5 points less than the 25% before",
        "Typical time to answer|4 h|Half took less, days off left out|1.3 days less than the 1.5 days before",
        "Typically late by|1.5 working days|0.5 working days more than the 1 working day before",
        "Waiting now|2|1 late|Same as before",
    })]
    [InlineData("ar", "تقريري", "مراجعات طُلبت مني", new[]
    {
        "طُلبت|15|أكثر بمقدار 3 عن 12 سابقًا",
        "متأخرة|20٪|3 من 15|أقل بمقدار 5 نقاط عن 25٪ سابقًا",
        "الوقت المعتاد للرد|4 ساعات|نصفها أسرع من ذلك، دون أيام العطلة|أقل بمقدار 1.3 يوم عن 1.5 يوم سابقًا",
        "التأخر المعتاد|1.5 يوم عمل|أكثر بمقدار 0.5 يوم عمل عن يوم عمل واحد سابقًا",
        "بالانتظار الآن|2|المتأخر منها: 1|كالفترة السابقة",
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
    [InlineData("en", "9 Sep – 8 Dec, compared with 10 Jun – 8 Sep", new[] { "Last 4 weeks", "Last 3 months", "Last 6 months", "Last 12 months", "Custom dates" })]
    [InlineData("ar", "9 سبتمبر – 8 ديسمبر، مقارنةً بـ 10 يونيو – 8 سبتمبر", new[] { "آخر 4 أسابيع", "آخر 3 أشهر", "آخر 6 أشهر", "آخر 12 شهرًا", "تواريخ محددة" })]
    public void It_starts_on_three_months_and_names_both_periods(string code, string dates, string[] periods)
    {
        UseLanguage(code);

        IRenderedComponent<MyReportPage> page = RenderPage();

        Assert.Equal(ReportPeriod.ThreeMonths, Assert.Single(_asked).Period);
        Assert.Equal("1", page.Find("#report-period").GetAttribute("value"));
        Assert.Equal(periods, page.FindAll("#report-period option").Select(option => option.TextContent.Trim()));
        Assert.Equal(dates, Plain(page.Find("#report-dates").TextContent));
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

        ReportPeriodQuery asked = Assert.Single(_asked);
        Assert.Equal((period, from, to), (asked.Period, asked.From?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), asked.To?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void Picking_a_period_puts_it_in_the_address_and_own_dates_start_as_those_shown()
    {
        UseLanguage("en");
        IRenderedComponent<MyReportPage> page = RenderPage();
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

        page.Find("#report-period").Change("0");
        string weeks = navigation.Uri;
        page.Find("#report-period").Change("4");
        string own = navigation.Uri;
        page.Find("#report-period").Change("1");

        Assert.EndsWith("/reports/me?period=4w", weeks);
        Assert.EndsWith("/reports/me?period=own&from=2026-09-09&to=2026-12-08", own);
        Assert.EndsWith("/reports/me", navigation.Uri);
    }

    [Theory]
    [InlineData("en", "Nothing to compare with before", "None", "0%")]
    [InlineData("ar", "لا شيء للمقارنة قبلها", "لا يوجد", "0٪")]
    public void With_nothing_asked_before_no_figure_is_compared_and_one_that_cannot_be_measured_says_so(string code, string nothing, string none, string noShare)
    {
        UseLanguage(code);
        Answer(new ReviewFigures { Asked = 2, Waiting = 2 }, new ReviewFigures());

        IRenderedComponent<MyReportPage> page = RenderPage();

        Assert.All(page.FindAll(".report-change"), change => Assert.Equal(nothing, change.TextContent.Trim()));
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

        Assert.Equal(message, page.Find("#report-empty").TextContent.Trim());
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

    private static string Plain(string text) => text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty).Replace("\u200e", string.Empty).Replace("\u200f", string.Empty).Replace("\u061c", string.Empty).Replace('\u00a0', ' ').Trim();

    private void Answer(ReviewFigures now, ReviewFigures before) =>
        Server.Answer<IReportService, ReportPeriodQuery, MyReport>(service => service.GetMineAsync(default!, default), query =>
        {
            _asked.Add(query);
            return new MyReport(DATES, now, before);
        });

    private IRenderedComponent<MyReportPage> RenderPage(string query = "")
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(MyReportPage.ROUTE + query);
        IRenderedComponent<MyReportPage> page = Render<MyReportPage>();
        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".skeleton")));
        return page;
    }
}
