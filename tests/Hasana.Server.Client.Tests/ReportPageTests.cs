using Bunit;
using Hasana.Application.Portfolios;
using Hasana.Application.Refusals;
using Hasana.Application.Reports;
using Hasana.Application.Teams;
using Hasana.Domain.Teams;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>The pages of a team's and a portfolio's Report.</summary>
public sealed class ReportPageTests : LocalisedContextBase
{
    private const string INVALID_PERIOD = "Pick a first and a last day, the first no later than the last and at most ten years apart.";

    private static readonly ReportDates DATES = new(new DateOnly(2026, 9, 9), new DateOnly(2026, 12, 8));

    private static readonly CycleFigures TASKS = new() { Completed = 5, Typical = TimeSpan.FromDays(3), Longest = TimeSpan.FromDays(4), ReviewShare = 0.25 };

    private static readonly ReviewFigures REVIEWS = new() { Asked = 4, Late = 1 };

    private static readonly WorkReport REPORT = DefaultServerAnswers.EMPTY_REPORT with { Dates = DATES, Tasks = TASKS, Reviews = REVIEWS, Points = [new ReportPoint(DATES, TASKS, REVIEWS)] };

    private readonly StubChangeFeed _feed = new();

    public ReportPageTests()
    {
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero)));
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(TeamRole.Member, TeamRight.SeeWorkload)));
        Server.Answer<IReportService, WorkReport>(service => service.GetTeamAsync(0, default!, default), REPORT);
        Server.Answer<IReportService, WorkReport>(service => service.GetPortfolioAsync(0, default!, default), REPORT);
    }

    [Theory]
    [InlineData("en", "Report", new[] { "Completed tasks", "Typical cycle time", "Waiting for reviews", "Late reviews", "Typical wait in Intake" }, new[] { "Cycle time, in days", "Reviews asked" })]
    [InlineData("ar", "التقرير", new[] { "المهام المكتملة", "زمن الإنجاز المعتاد", "بانتظار المراجعة", "مراجعات متأخرة", "الانتظار المعتاد في طلبات الفريق" }, new[] { "زمن الإنجاز بالأيام", "المراجعات المطلوبة" })]
    public void A_team_s_Report_is_a_tab_of_the_team_with_five_figures_and_two_charts(string code, string tab, string[] figures, string[] charts)
    {
        UseLanguage(code);

        IRenderedComponent<TeamReportPage> page = ShowTeam();

        Assert.Equal("Art", page.Find("h1").TextContent.Trim());
        Assert.Equal(tab, page.Find("#team-views [aria-selected=true]").TextContent.Trim());
        Assert.Equal(figures, page.FindAll(".report-figure dt").Select(name => name.TextContent.Trim()));
        Assert.Equal(charts, page.FindAll(".report-chart h2").Select(heading => heading.TextContent));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Report", "Portfolios")]
    [InlineData("ar", "التقرير", "المحافظ")]
    public void A_portfolio_s_Report_leads_back_to_the_portfolio(string code, string title, string portfolios)
    {
        UseLanguage(code);

        IRenderedComponent<PortfolioReportPage> page = ShowPortfolio();

        Assert.Equal(title, page.Find("h1").TextContent.Trim());
        Assert.Contains(portfolios, page.Find(".breadcrumbs").TextContent, StringComparison.Ordinal);
        Assert.NotNull(page.Find($".breadcrumbs a[href='/portfolios/{DefaultServerAnswers.ROADMAP}']"));
        Assert.Equal(5, page.FindAll(".report-figure").Count);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Only members of the team or a team above it, and workspace admins, can open its report.")]
    [InlineData("ar", "يستطيع أعضاء الفريق أو فريق أعلى منه ومسؤولو مساحة العمل فقط فتح تقريره.")]
    public void Someone_who_may_not_open_a_team_s_Report_reads_why_and_nothing_else(string code, string message)
    {
        UseLanguage(code);
        Server.Refuse<IReportService, WorkReport>(service => service.GetTeamAsync(0, default!, default), Refusal.ReportNotAllowed);

        IRenderedComponent<TeamReportPage> page = ShowTeam();

        Assert.Equal(message, page.Find("[role=alert]").TextContent.Trim());
        Assert.Empty(page.FindAll("h1, #report-period"));
    }

    [Fact]
    public void A_refused_period_can_still_be_changed_on_both()
    {
        UseLanguage("en");
        Server.Refuse<IReportService, WorkReport>(service => service.GetTeamAsync(0, default!, default), Refusal.InvalidReportPeriod);
        Server.Refuse<IReportService, WorkReport>(service => service.GetPortfolioAsync(0, default!, default), Refusal.InvalidReportPeriod);

        IRenderedComponent<TeamReportPage> team = ShowTeam();
        IRenderedComponent<PortfolioReportPage> portfolio = ShowPortfolio();

        Assert.Equal((INVALID_PERIOD, INVALID_PERIOD), (team.Find("[role=alert]").TextContent.Trim(), portfolio.Find("[role=alert]").TextContent.Trim()));
        Assert.NotNull(team.Find("#report-period"));
        Assert.NotNull(portfolio.Find("#report-period"));
    }

    [Fact]
    public void An_open_Report_watches_nothing_and_is_read_again_only_for_another_period_or_team()
    {
        UseLanguage("en");
        IRenderedComponent<TeamReportPage> page = ShowTeam();
        page.Render();
        Assert.Single(SentToTeams());
        Assert.Empty(_feed.Watching);

        page.Find("#report-period-FourWeeks").Change(true);
        page.WaitForAssertion(() => Assert.Equal([ReportPeriod.ThreeMonths, ReportPeriod.FourWeeks], SentToTeams().Select(query => query.Period)));
        page.Render(parameters => parameters.Add(report => report.TeamId, DefaultServerAnswers.CHARACTERS));

        page.WaitForAssertion(() => Assert.Equal(3, SentToTeams().Count));
        page.WaitForAssertion(() => Assert.Equal("الشخصيات", page.Find("h1").TextContent.Trim()));
    }

    [Fact]
    public async Task The_Report_shown_stands_dimmed_while_another_period_is_read()
    {
        IRenderedComponent<TeamReportPage> page = ShowTeam();
        TaskCompletionSource<WorkReport> read = Server.HoldNext<IReportService, WorkReport>(service => service.GetTeamAsync(0, default!, default));

        page.Find("#report-period-FourWeeks").Change(true);

        page.WaitForAssertion(() => Assert.Equal("true", page.Find("#report-sheet").GetAttribute("aria-busy")));
        Assert.True(page.Find("#report-period-FourWeeks").HasAttribute("checked"));
        Assert.Equal(5, page.FindAll(".report-figure").Count);

        await page.InvokeAsync(() => read.SetResult(REPORT));
        page.WaitForAssertion(() => Assert.Equal("false", page.Find("#report-sheet").GetAttribute("aria-busy")));
    }

    [Fact]
    public void Another_period_of_a_portfolio_s_Report_reads_the_portfolio_s_name_no_second_time()
    {
        UseLanguage("en");
        IRenderedComponent<PortfolioReportPage> page = ShowPortfolio();

        page.Find("#report-period-FourWeeks").Change(true);

        page.WaitForAssertion(() => Assert.Equal(2, Server.Sent<IReportService, ReportQuery>(service => service.GetPortfolioAsync(0, default!, default), 1).Count()));
        Assert.Equal([DefaultServerAnswers.ROADMAP], Server.Sent<IPortfolioService, long>(service => service.GetPortfolioSummaryAsync(0, default)));
    }

    private IReadOnlyList<ReportQuery> SentToTeams() => Server.Sent<IReportService, ReportQuery>(service => service.GetTeamAsync(0, default!, default), 1).ToList();

    private IRenderedComponent<TeamReportPage> ShowTeam()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(TeamReportPage.PathOf(DefaultServerAnswers.ART));
        IRenderedComponent<TeamReportPage> page = Render<TeamReportPage>(parameters => parameters.Add(report => report.TeamId, DefaultServerAnswers.ART));
        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".skeleton")));
        return page;
    }

    private IRenderedComponent<PortfolioReportPage> ShowPortfolio()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(PortfolioReportPage.PathOf(DefaultServerAnswers.ROADMAP));
        IRenderedComponent<PortfolioReportPage> page = Render<PortfolioReportPage>(parameters => parameters.Add(report => report.PortfolioId, DefaultServerAnswers.ROADMAP));
        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".skeleton")));
        return page;
    }
}
