using Bunit;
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

    private static readonly ReportLink LAUNCHES = new(new ReportSubject(ReportSubjectKind.Portfolio, 1), "إطلاقات", "Art");

    public ReportsPageTests() => Answer(new ReportList([ART, CHARACTERS], [SPRING], [LAUNCHES], [SPRING, ART]));

    [Theory]
    [InlineData("en", "Reports", "My report", new[]
    {
        "For you|My report: Only you see it > /reports/me|Spring release: Project in Art > /projects/1?view=report|Art: Team > /teams/1/report",
        "My teams|Art: Team > /teams/1/report|Characters: Team in Art > /teams/2/report",
        "Pinned projects|Spring release: Project in Art > /projects/1?view=report",
        "Portfolios of my teams|إطلاقات: Portfolio in Art > /portfolios/1/report",
    })]
    [InlineData("ar", "التقارير", "تقريري", new[]
    {
        "لك|تقريري: لا يراه أحد سواك > /reports/me|Spring release: مشروع في Art > /projects/1?view=report|Art: فريق > /teams/1/report",
        "فرقي|Art: فريق > /teams/1/report|Characters: فريق في Art > /teams/2/report",
        "المشاريع المثبتة|Spring release: مشروع في Art > /projects/1?view=report",
        "محافظ فرقي|إطلاقات: محفظة في Art > /portfolios/1/report",
    })]
    public void My_report_comes_first_then_each_list_with_what_every_Report_is_on(string code, string title, string mine, string[] sections)
    {
        UseLanguage(code);

        IRenderedComponent<ReportsPage> page = Show();

        Assert.Equal(title, page.Find("h1").TextContent.Trim());
        Assert.Equal((mine, "/reports/me", "my-report"), (page.Find("#my-report a").TextContent, page.Find("#my-report a").GetAttribute("href"), page.FindAll(".report-card")[0].Id));
        Assert.Equal(sections, page.FindAll("section").Select(section => string.Join('|',
        [
            section.QuerySelector("h2")!.TextContent,
            .. section.QuerySelectorAll("li").Select(row => $"{row.QuerySelector("a")!.TextContent}: {Plain(row.QuerySelector("a ~ span")!.TextContent)} > {row.QuerySelector("a")!.GetAttribute("href")}"),
        ])));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Lists_with_nothing_in_them_are_left_out()
    {
        UseLanguage("en");
        Answer(new ReportList([], [], [], []));

        IRenderedComponent<ReportsPage> page = Show();

        Assert.Equal("my-report", Assert.Single(page.FindAll(".report-card")).Id);
        Assert.NotNull(page.Find("#find-report"));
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
