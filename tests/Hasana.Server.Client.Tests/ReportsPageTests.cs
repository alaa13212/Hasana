using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Refusals;
using Hasana.Application.Reports;
using Hasana.Domain.Reports;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>The page that leads to every Report a person may open.</summary>
public sealed class ReportsPageTests : LocalisedContextBase
{
    private static readonly ReportLink ART = new(new ReportSubject(ReportSubjectKind.Team, 1), "Art", null);

    private static readonly ReportLink CHARACTERS = new(new ReportSubject(ReportSubjectKind.Team, 2), "Characters", "Art");

    private static readonly ReportLink SPRING = new(new ReportSubject(ReportSubjectKind.Project, 1), "Spring release", "Art");

    private static readonly ReportLink ENGINE = new(new ReportSubject(ReportSubjectKind.Project, 9), "Engine", "Air");

    private static readonly ReportLink LAUNCHES = new(new ReportSubject(ReportSubjectKind.Portfolio, 1), "إطلاقات", "Art");

    private static readonly ReportDates WEEKS = new(new DateOnly(2026, 11, 11), new DateOnly(2026, 12, 8));

    private static readonly ReportGlance BUSY = new(WEEKS, new CycleFigures { Completed = 12, Typical = TimeSpan.FromHours(48) }, new CycleFigures { Completed = 9 }, new ReviewFigures { Asked = 6, Late = 2 }, new ReviewFigures { Asked = 4 })
    {
        CompletedByWeek = [4, 0, 2, 6],
    };

    private static readonly ReportGlance NOTHING = new(WEEKS, new CycleFigures(), new CycleFigures(), new ReviewFigures(), new ReviewFigures()) { CompletedByWeek = [0, 0, 0, 0] };

    public ReportsPageTests()
    {
        Answer(new ReportList([ART, CHARACTERS], [SPRING], [LAUNCHES], [SPRING, ENGINE, ART]));
        Server.Answer<IReportService, ReportGlance>(service => service.GetMyGlanceAsync(default), BUSY);
        Server.Answer<IReportService, ReportSubject, ReportGlance>(service => service.GetGlanceAsync(default, default), subject => subject == ART.Subject ? BUSY : NOTHING);
    }

    [Theory]
    [InlineData("en", "Reports", new[]
    {
        "Opened lately|Engine: Project in Air > /projects/9?view=report&period=4w",
        "My teams|Art: Team > /teams/1/report?period=4w|Characters: Team in Art > /teams/2/report?period=4w",
        "Pinned projects|Spring release: Project in Art > /projects/1?view=report&period=4w",
        "Portfolios of my teams|إطلاقات: Portfolio in Art > /portfolios/1/report?period=4w",
    })]
    [InlineData("ar", "التقارير", new[]
    {
        "فُتحت مؤخرًا|Engine: مشروع في Air > /projects/9?view=report&period=4w",
        "فرقي|Art: فريق > /teams/1/report?period=4w|Characters: فريق في Art > /teams/2/report?period=4w",
        "المشاريع المثبتة|Spring release: مشروع في Art > /projects/1?view=report&period=4w",
        "محافظ فرقي|إطلاقات: محفظة في Art > /portfolios/1/report?period=4w",
    })]
    public void Each_list_tells_what_every_Report_is_on_and_one_opened_lately_shows_once(string code, string title, string[] sections)
    {
        UseLanguage(code);

        IRenderedComponent<ReportsPage> page = Show();

        Assert.Equal(title, page.Find("h1").TextContent.Trim());
        Assert.Equal("my-report", page.FindAll("section")[0].Id);
        Assert.Equal(sections, page.FindAll("section").Skip(1).Select(section => string.Join('|',
        [
            section.QuerySelector("h2")!.TextContent,
            .. section.QuerySelectorAll("li").Select(row => $"{row.QuerySelector("a")!.TextContent}: {Plain(row.QuerySelector("a ~ span")!.TextContent)} > {row.QuerySelector("a")!.GetAttribute("href")}"),
        ])));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Completed in 4 weeks12", "3 more than the 9 before", "A task typically took 2 days · 2 late reviews", "Completed in 4 weeks: 4, 0, 2, 6, week by week", "No completed task counts in the last 8 weeks.")]
    [InlineData("ar", "أُنجزت خلال 4 أسابيع12", "أكثر بمقدار 3 عن 9 سابقًا", "تستغرق المهمة عادةً يومين · مراجعتان متأخرتان", "أُنجزت خلال 4 أسابيع: 4، 0، 2، 6، أسبوعًا بعد أسبوع", "لا توجد مهام مكتملة محسوبة خلال آخر 8 أسابيع.")]
    public void A_card_tells_how_the_last_four_weeks_went(string code, string completed, string change, string facts, string weeks, string none)
    {
        UseLanguage(code);

        IRenderedComponent<ReportsPage> page = Show();

        IElement figure = page.Find("#report-teams-team-1-completed");
        Assert.Equal(completed, figure.QuerySelector("dt")!.TextContent + figure.QuerySelector(".report-value")!.TextContent.Trim());
        Assert.Equal(change, Plain(figure.QuerySelector(".report-change")!.TextContent));
        Assert.Equal(facts, Plain(page.Find("#report-teams-team-1 .report-card-facts").TextContent));
        Assert.Equal(weeks, Plain(page.Find("#report-teams-team-1 .week-bars").GetAttribute("aria-label")!));
        Assert.Equal(none, page.Find("#report-teams-team-2 .report-card-facts").TextContent);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "My report", "Completed tasks,Typical cycle time,Reviews asked of me,Late reviews")]
    [InlineData("ar", "تقريري", "المهام المكتملة,زمن الإنجاز المعتاد,مراجعات طُلبت مني,مراجعات متأخرة")]
    public void My_report_leads_with_its_figures_and_opens_on_the_same_weeks(string code, string name, string figures)
    {
        UseLanguage(code);

        IRenderedComponent<ReportsPage> page = Show();

        IElement heading = page.Find("#my-report h2 a");
        Assert.Equal((name, "/reports/me?period=4w"), (heading.TextContent.Trim(), heading.GetAttribute("href")));
        Assert.Equal(figures.Split(','), page.FindAll("#my-report dt").Select(figure => figure.TextContent));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Nothing to tell yet.")]
    [InlineData("ar", "لا شيء لعرضه بعد.")]
    public void Someone_new_reads_what_will_show_and_lists_with_nothing_in_them_are_left_out(string code, string empty)
    {
        UseLanguage(code);
        Answer(new ReportList([], [], [], []));
        Server.Answer<IReportService, ReportGlance>(service => service.GetMyGlanceAsync(default), NOTHING);

        IRenderedComponent<ReportsPage> page = Show();

        Assert.StartsWith(empty, page.Find("#my-report-empty").TextContent, StringComparison.Ordinal);
        Assert.Empty(page.FindAll(".report-card"));
        Assert.NotNull(page.Find("#find-report"));
    }

    [Fact]
    public void A_Report_that_can_no_longer_be_opened_shows_without_figures_and_holds_up_no_other()
    {
        Server.Answer<IReportService, ReportSubject, ReportGlance>(service => service.GetGlanceAsync(default, default),
            subject => subject == ART.Subject ? throw new RefusedException(Refusal.ReportNotAllowed) : BUSY);

        IRenderedComponent<ReportsPage> page = Show();

        Assert.Empty(page.FindAll("#report-teams-team-1 .report-figure"));
        Assert.Single(page.FindAll("#report-teams-team-2 .report-figure"));
        Assert.Empty(page.FindAll("[role=alert]"));
    }

    [Fact]
    public void Figures_that_arrive_together_all_show()
    {
        TaskCompletionSource<ReportGlance> reading = Server.Hold<IReportService, ReportGlance>(service => service.GetGlanceAsync(default, default));
        IRenderedComponent<ReportsPage> page = Render<ReportsPage>();

        reading.SetResult(BUSY);

        page.WaitForAssertion(() => Assert.Equal(page.FindAll(".report-card").Count, page.FindAll(".report-card .report-figure").Count));
    }

    [Fact]
    public void Figures_are_read_for_the_first_Reports_of_a_long_list_alone()
    {
        Answer(new ReportList(Enumerable.Range(1, ReportsPage.MAX_GLANCES + 3).Select(id => new ReportLink(new ReportSubject(ReportSubjectKind.Team, id), $"Team {id}", null)).ToList(), [], [], []));

        IRenderedComponent<ReportsPage> page = Show();

        Assert.Equal(ReportsPage.MAX_GLANCES + 3, page.FindAll(".report-card").Count);
        Assert.Equal(ReportsPage.MAX_GLANCES, Server.CallsTo<IReportService>(service => service.GetGlanceAsync(default, default)).Count);
    }

    [Theory]
    [InlineData("en", "Portfolio in Art", "No report you can open matches “Launch”.")]
    [InlineData("ar", "محفظة في Art", "لا يوجد تقرير يمكنك فتحه يطابق «Launch».")]
    public void The_box_finds_a_Report_and_opens_it(string code, string detail, string none)
    {
        UseLanguage(code);
        Server.Answer<IReportListService, FindReportForm, IReadOnlyList<ReportLink>>(service => service.FindAsync(default!, default), form => form.Text == "إطلاق" ? [LAUNCHES] : []);
        IRenderedComponent<ReportsPage> page = Show();

        page.SearchFor("find-report", "Launch");
        page.WaitForAssertion(() => Assert.Equal(none, Plain(page.Find("#find-report-none").TextContent)));
        page.Find("#find-report-search").Input("إطلاق");
        page.WaitForAssertion(() => Assert.Contains(detail, Plain(page.Find("#find-report-option-0").TextContent), StringComparison.Ordinal));
        page.Find("#find-report-option-0").Click();

        Assert.EndsWith("/portfolios/1/report", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    private static string Plain(string text) => text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty).Trim();

    private void Answer(ReportList list) => Server.Answer<IReportListService, ReportList>(service => service.GetAsync(default), list);

    private IRenderedComponent<ReportsPage> Show()
    {
        IRenderedComponent<ReportsPage> page = Render<ReportsPage>();
        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".skeleton")));
        return page;
    }
}
