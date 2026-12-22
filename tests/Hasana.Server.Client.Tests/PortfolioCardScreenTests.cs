using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Portfolios;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class PortfolioCardScreenTests : LocalisedContextBase
{
    private const long NESTED = 70;
    private const long DEEPER = 71;
    private const string LAUNCH_CARD = "#portfolio-project-1";
    private const string BACKLOG_CARD = "#portfolio-project-2";
    private const string NESTED_CARD = "#portfolio-portfolio-70";

    private static readonly PortfolioFieldSummary BUDGET = new(2, "Budget", CustomFieldKind.Number, []);
    private static readonly NestedPortfolioRow LAUNCHES = new(9, NESTED, "Launches", ItemVisibility.Public, "Art", new PortfolioRollup(2, 1, 0, null), []);

    public PortfolioCardScreenTests()
    {
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
    }

    [Theory]
    [InlineData("en", "Project owner,Milestones,Late tasks,Start date", "More fields", "Owning team,Last status update,Next milestone,Budget")]
    [InlineData("ar", "مالك المشروع,المعالم,المهام المتأخرة,تاريخ البدء", "حقول أخرى", "الفريق المالك,آخر تحديث للحالة,المعلم التالي,Budget")]
    public void A_card_names_the_summary_columns_in_the_tables_order_and_folds_the_others_under_More_fields(string code, string summary, string more, string folded)
    {
        UseLanguage(code);
        Answer(DefaultServerAnswers.ROADMAP_DETAIL with
        {
            Columns =
            [
                PortfolioColumn.OwningTeam, PortfolioColumn.ProjectOwner, PortfolioColumn.MilestoneProgress, PortfolioColumn.LateTasks, PortfolioColumn.LastStatusUpdate,
                PortfolioColumn.StartDate, PortfolioColumn.NextMilestone,
            ],
            Fields = [BUDGET],
        });

        IRenderedComponent<PortfolioPage> page = Show();

        Assert.Equal(summary.Split(','), Labels(page, $"{LAUNCH_CARD} td:not(.is-more)"));
        Assert.Equal(folded.Split(','), Labels(page, $"{LAUNCH_CARD} td.is-more"));
        IElement button = page.Find($"{LAUNCH_CARD}-more");
        Assert.Equal((more, "false"), (button.TextContent.Trim(), button.GetAttribute("aria-expanded")));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void More_fields_unfolds_one_card_and_folds_it_again()
    {
        UseLanguage("en");
        IRenderedComponent<PortfolioPage> page = Show();

        page.Find($"{LAUNCH_CARD}-more").Click();

        Assert.Equal("true", page.Find($"{LAUNCH_CARD}-more").GetAttribute("aria-expanded"));
        Assert.Equal(["portfolio-project-1"], page.FindAll("tr.is-unfolded").Select(row => row.Id));
        page.Find($"{LAUNCH_CARD}-more").Click();
        Assert.Empty(page.FindAll("tr.is-unfolded"));
    }

    [Theory]
    [InlineData("en", "Owning team,Project owner,Late tasks,Waiting in Intake", "Portfolio")]
    [InlineData("ar", "الفريق المالك,مالك المشروع,المهام المتأخرة,بانتظار طلبات الفريق", "محفظة")]
    public void A_card_leaves_out_the_columns_that_never_apply_to_its_kind_of_item(string code, string backlog, string kind)
    {
        UseLanguage(code);
        Answer(DefaultServerAnswers.ROADMAP_DETAIL with { Columns = Enum.GetValues<PortfolioColumn>(), Portfolios = [LAUNCHES] });

        IRenderedComponent<PortfolioPage> page = Show();

        Assert.Empty(page.FindAll($"{LAUNCH_CARD} .is-inapplicable"));
        Assert.Equal(backlog.Split(','), Labels(page, $"{BACKLOG_CARD} td:not(.is-inapplicable)"));
        Assert.Equal(backlog.Split(',').Take(1), Labels(page, $"{NESTED_CARD} td:not(.is-inapplicable)"));
        Assert.Equal(kind, page.Find($"{NESTED_CARD} .portfolio-kind").TextContent);
    }

    [Fact]
    public void A_card_with_nothing_beyond_its_summary_has_no_More_fields()
    {
        UseLanguage("en");
        Answer(DefaultServerAnswers.ROADMAP_DETAIL with { Columns = [PortfolioColumn.ProjectOwner, PortfolioColumn.LastStatusUpdate], Portfolios = [LAUNCHES] });

        IRenderedComponent<PortfolioPage> page = Show();

        Assert.Equal(["portfolio-project-1-more"], page.FindAll("[id^=portfolio-][id$=-more]").Select(button => button.Id));
    }

    [Theory]
    [InlineData("en", "Back to \u2068Launches\u2069", "Back to \u2068Roadmap\u2069")]
    [InlineData("ar", "العودة إلى \u2068Launches\u2069", "العودة إلى \u2068Roadmap\u2069")]
    public void Going_back_from_a_portfolio_two_levels_down_still_leads_back_to_the_first(string code, string toLaunches, string toRoadmap)
    {
        UseLanguage(code);
        Server.Answer<IPortfolioService, long, PortfolioSummary>(service => service.GetPortfolioSummaryAsync(0, default),
            id => new PortfolioSummary(id, id == NESTED ? "Launches" : "Roadmap", ItemVisibility.Public, DefaultServerAnswers.ART, "Art"));
        Answer(DefaultServerAnswers.ROADMAP_DETAIL with { Id = NESTED, Portfolios = [LAUNCHES with { PortfolioId = DEEPER }] });

        IRenderedComponent<PortfolioPage> nested = Open($"/portfolios/{NESTED}?from=51", NESTED);
        string down = nested.Find($"#portfolio-portfolio-{DEEPER} a.row-link").GetAttribute("href")!;
        IElement back = Open(down, DEEPER).Find("#portfolio-back");
        Assert.Equal(($"/portfolios/{NESTED}?from=51", toLaunches), (back.GetAttribute("href"), back.GetAttribute("aria-label")));

        IElement backAgain = Open(back.GetAttribute("href")!, NESTED).Find("#portfolio-back");
        Assert.Equal(("/portfolios/51", toRoadmap), (backAgain.GetAttribute("href"), backAgain.GetAttribute("aria-label")));
    }

    [Fact]
    public void Leaving_the_trail_of_a_shown_portfolio_takes_its_back_arrow_away_while_it_is_read_again()
    {
        UseLanguage("en");
        Answer(DefaultServerAnswers.ROADMAP_DETAIL with { Id = NESTED });
        IRenderedComponent<PortfolioPage> page = Open($"/portfolios/{NESTED}?from=51", NESTED);
        Assert.NotEmpty(page.FindAll("#portfolio-back"));
        TaskCompletionSource<PortfolioDetail> pending = Server.Hold<IPortfolioService, PortfolioDetail>(service => service.GetPortfolioAsync(0, default));

        Services.GetRequiredService<NavigationManager>().NavigateTo($"/portfolios/{NESTED}");

        Assert.Empty(page.FindAll("#portfolio-back"));
        Assert.Equal([PortfoliosPage.ROUTE], page.FindAll(".breadcrumbs a").Select(crumb => crumb.GetAttribute("href")));
        pending.SetResult(DefaultServerAnswers.ROADMAP_DETAIL with { Id = NESTED });
        page.WaitForAssertion(() => Assert.Empty(page.FindAll("#portfolio-back")));
    }

    [Fact]
    public void A_parent_read_after_its_trail_was_left_brings_no_back_arrow()
    {
        UseLanguage("en");
        Answer(DefaultServerAnswers.ROADMAP_DETAIL with { Id = NESTED });
        TaskCompletionSource<PortfolioSummary> parent = Server.Hold<IPortfolioService, PortfolioSummary>(service => service.GetPortfolioSummaryAsync(0, default));
        IRenderedComponent<PortfolioPage> page = Open($"/portfolios/{NESTED}?from=51", NESTED);
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/portfolios/{NESTED}");
        int renders = page.RenderCount;

        parent.SetResult(new PortfolioSummary(DefaultServerAnswers.ROADMAP, "Roadmap", ItemVisibility.Public, DefaultServerAnswers.ART, "Art"));

        page.WaitForState(() => page.RenderCount > renders);
        Assert.Empty(page.FindAll("#portfolio-back"));
    }

    private static IEnumerable<string> Labels(IRenderedComponent<PortfolioPage> page, string cells) =>
        page.FindAll($"{cells} > .portfolio-label").Select(label => label.TextContent.Trim());

    private void Answer(PortfolioDetail detail) => Server.Answer<IPortfolioService, PortfolioDetail>(service => service.GetPortfolioAsync(0, default), detail);

    private IRenderedComponent<PortfolioPage> Open(string address, long portfolioId)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(address);
        return Render<PortfolioPage>(parameters => parameters.Add(page => page.PortfolioId, portfolioId));
    }

    private IRenderedComponent<PortfolioPage> Show() => Render<PortfolioPage>(parameters => parameters.Add(page => page.PortfolioId, DefaultServerAnswers.ROADMAP));
}
