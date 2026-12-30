using Bunit;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>How the lists of every project and of every portfolio are ordered, grouped and searched, and what a person changes in them in place.</summary>
public sealed class DirectoryScreenTests : LocalisedContextBase
{
    private const string BY_TEAM = "hasana-portfolios-by-team";

    private readonly StubBrowserStorage _storage = new();

    public DirectoryScreenTests()
    {
        Services.AddSingleton<IBrowserStorage>(_storage);
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
    }

    [Theory]
    [InlineData("en", "Your portfolios", "Other portfolios")]
    [InlineData("ar", "محافظك", "محافظ أخرى")]
    public void The_portfolios_a_person_has_to_do_with_come_first(string code, string yours, string others)
    {
        UseLanguage(code);
        AnswerPortfolios([DefaultServerAnswers.PORTFOLIOS[0], DefaultServerAnswers.PORTFOLIOS[1] with { IsYours = true }]);

        IRenderedComponent<PortfoliosPage> page = Render<PortfoliosPage>();

        Assert.Equal([yours, others], Headings(page));
        Assert.Equal("Hiring", Assert.Single(page.FindAll("#portfolios .row-link")).TextContent);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Grouping_by_team_stays_in_the_browser_until_it_is_switched_off()
    {
        UseLanguage("en");
        IRenderedComponent<PortfoliosPage> page = Render<PortfoliosPage>();
        Assert.Empty(Headings(page));

        page.Find("#portfolios-by-team").Change(true);

        Assert.Equal(["Art", "Engineering"], Headings(page));
        Assert.Equal(["Art", "Engineering"], Headings(Render<PortfoliosPage>()));
        page.Find("#portfolios-by-team").Change(false);
        Assert.False(_storage.Values.ContainsKey(BY_TEAM));
        Assert.Empty(Headings(page));
    }

    [Fact]
    public void Typing_narrows_a_long_list_of_portfolios_by_name_or_team()
    {
        UseLanguage("en");
        AnswerPortfolios([.. Enumerable.Range(1, 6).Select(id => new PortfolioSummary(id, $"Plan {id}", ItemVisibility.Public, id % 2, id % 2 == 0 ? "Art" : "Web"))]);
        IRenderedComponent<PortfoliosPage> page = Render<PortfoliosPage>();

        page.Find("#find-portfolio").Input("art");
        Assert.Equal(3, page.FindAll("#portfolios li").Count);
        page.Find("#find-portfolio").Input("nothing");

        Assert.Contains("No portfolio matches", page.Markup, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "3 late", "1 On track, 2 At risk")]
    [InlineData("ar", "3 متأخرة", "1 على المسار، 2 معرّض للخطر")]
    public void A_portfolio_says_how_its_projects_stand(string code, string late, string standings)
    {
        UseLanguage(code);
        AnswerPortfolios([DefaultServerAnswers.PORTFOLIOS[0] with { Rollup = new PortfolioRollup(1, 2, 0, null) { ProjectCount = 4, LateCount = 3 } }]);

        IRenderedComponent<PortfoliosPage> page = Render<PortfoliosPage>();

        Assert.Equal(late, page.Find(".portfolio-late .cell-words").TextContent);
        Assert.Equal("3", page.Find(".portfolio-late .cell-value").TextContent);
        Assert.Equal(standings, page.Find("[role=img]").GetAttribute("aria-label"));
        Assert.Equal("4", page.Find(".portfolio-size .cell-value").TextContent);
    }

    [Fact]
    public void A_project_changed_in_the_list_shows_at_once_and_goes_back_when_it_is_refused()
    {
        UseLanguage("en");
        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetProjectsAsync(default), [DefaultServerAnswers.PROJECTS[1] with { CanEdit = true }]);
        TaskCompletionSource<long> posting = Server.Hold<IStatusUpdateService, long>(service => service.PostAsync(default!, default));
        IRenderedComponent<ProjectsPage> page = Render<ProjectsPage>();
        string status = $"#project-status-{DefaultServerAnswers.PROJECTS[1].Id}";
        Assert.Equal("No status yet", page.Find(status).TextContent.Trim());

        page.Find(status).Click();
        page.Find($"{status}-option-0").Click();

        Assert.Equal("On track", page.Find(status).TextContent.Trim());
        Assert.Equal(StatusUpdateValue.OnTrack, Assert.Single(Server.Sent<IStatusUpdateService, NewStatusUpdateForm>(service => service.PostAsync(default!, default))).Value);
        posting.SetException(new RefusedException(Refusal.ProjectChangeNotAllowed));
        page.WaitForAssertion(() => Assert.Equal("No status yet", page.Find(status).TextContent.Trim()));
    }

    [Fact]
    public void Picking_Complete_in_the_list_opens_the_composer_with_it_chosen_and_posts_nothing()
    {
        UseLanguage("en");
        ProjectSummary project = DefaultServerAnswers.PROJECTS[1] with { CanEdit = true };
        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetProjectsAsync(default), [project]);
        IRenderedComponent<ProjectsPage> page = Render<ProjectsPage>();

        page.Find($"#project-status-{project.Id}").Click();
        page.Find($"#project-status-{project.Id}-option-{(int)StatusUpdateValue.Complete}").Click();

        Assert.EndsWith(ProjectLink.NewStatusUpdatePathOf(project.Id, StatusUpdateValue.Complete), Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
        Assert.Empty(Server.Sent<IStatusUpdateService, NewStatusUpdateForm>(service => service.PostAsync(default!, default)));
        Assert.Equal("No status yet", page.Find($"#project-status-{project.Id}").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "At risk", "No status yet", "No status since reopening", "Status late")]
    [InlineData("ar", "معرّض للخطر", "لا حالة بعد", "لا حالة منذ إعادة الفتح", "تحديث الحالة متأخر")]
    public void A_late_Status_update_is_marked_beside_the_status_or_the_lack_of_one(string code, string atRisk, string none, string reopened, string late)
    {
        UseLanguage(code);
        ProjectSummary project = DefaultServerAnswers.PROJECTS[1] with { CanEdit = true, Status = new ProjectStatusReadout(null, IsLate: true) };
        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetProjectsAsync(default),
            [project with { Id = 11, Status = new ProjectStatusReadout(StatusUpdateValue.AtRisk, IsLate: true) }, project with { Id = 12 }, project with { Id = 13, Status = new ProjectStatusReadout(null, Gap: StatusGap.SinceReopening, IsLate: true) }, project with { Id = 14, Status = default }]);
        Server.Hold<IStatusUpdateService, long>(service => service.PostAsync(default!, default));

        IRenderedComponent<ProjectsPage> page = Render<ProjectsPage>();

        Assert.Equal([atRisk, none, reopened, none], new[] { 11, 12, 13, 14 }.Select(id => page.Find($"#project-status-{id} :is(.status-badge, .text-muted)").TextContent));
        Assert.Equal([late, late, late], page.FindAll("#projects .status-late").Select(mark => mark.TextContent));
        Assert.Contains($"{reopened} · {late}", page.Find("#project-status-13").GetAttribute("aria-label"), StringComparison.Ordinal);
        AssertFitsAPhone(page);

        page.Find("#project-status-11").Click();
        page.Find("#project-status-11-option-0").Click();
        Assert.Equal(2, page.FindAll("#projects .status-late").Count);
    }

    private static IReadOnlyList<string> Headings<TPage>(IRenderedComponent<TPage> page) where TPage : IComponent =>
        page.FindAll("section h2").Select(heading => heading.TextContent.Trim().Trim('\u2068', '\u2069')).ToList();

    private void AnswerPortfolios(IReadOnlyList<PortfolioSummary> portfolios) =>
        Server.Answer<IPortfolioService, IReadOnlyList<PortfolioSummary>>(service => service.GetPortfoliosAsync(default), portfolios);
}
