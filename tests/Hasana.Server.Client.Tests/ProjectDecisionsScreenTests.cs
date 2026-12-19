using Bunit;
using Hasana.Application.Decisions;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.Reviews;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class ProjectDecisionsScreenTests : LocalisedContextBase
{
    private static readonly PersonSummary SARA = new(9, "Sara Nasser", "sara@alnoor.example");

    private static readonly ProjectDecision PICKED = new(1, 31, "Sketch the hero", "Which style?", DecisionOutcome.OptionPicked, "Flat", "Ships sooner", SARA, DefaultServerAnswers.POSTED);

    private static readonly ProjectDecision DECLINED = new(2, 32, "Add a mascot", "Do we add one?", DecisionOutcome.Declined, string.Empty, "No budget", SARA, DefaultServerAnswers.POSTED);

    private readonly StubChangeFeed _feed = new();

    public ProjectDecisionsScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<TimeProvider>(new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DefaultServerAnswers.POSTED));
        AnswerDecisions(new ProjectDecisions([PICKED, DECLINED], [SARA], false));
    }

    [Theory]
    [InlineData("en", "Decisions", "What|Decider|Date|Source task|", "Picked", "Declined", "Proposal declined", "Filter", "Search what and why", "Any decider", "Source task")]
    [InlineData("ar", "القرارات", "القرار|صاحب القرار|التاريخ|المهمة المصدر|", "مُختار", "مرفوض", "رُفض المقترح", "تصفية", "ابحث في القرار وسببه", "أي صاحب قرار", "المهمة المصدر")]
    public void The_tab_lists_each_Decision_with_its_tag_and_filters_in_the_interface_language(
        string code, string tab, string columns, string picked, string declined, string proposal, string chip, string search, string anyone, string source)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(tab, page.Find("#view-decisions").TextContent);
        Assert.Equal("true", page.Find("#view-decisions").GetAttribute("aria-selected"));
        Assert.Equal(columns.Split('|'), page.FindAll(".decision-table th").Select(column => column.TextContent));
        Assert.Equal([picked, declined], page.FindAll(".decision-table .decision-tag").Select(tag => tag.TextContent.Trim()));
        Assert.Contains("Flat", page.Find("#project-decision-1").TextContent);
        Assert.Contains("Ships sooner", page.Find("#project-decision-1").TextContent);
        Assert.Contains(proposal, page.Find("#project-decision-2").TextContent);
        Assert.Equal("Sketch the hero", page.Find("#project-decision-1 .decision-source").TextContent.Trim());
        Assert.Equal(chip, page.Find("#decisions-filter-chip").TextContent.Trim());
        Assert.Equal(search, page.Find("#decisions-text").GetAttribute("placeholder"));
        Assert.Equal([anyone, "Sara Nasser"], page.FindAll("#decisions-decider option").Select(option => option.TextContent));
        Assert.Equal(source, page.Find("#decisions-source").GetAttribute("placeholder"));
        Assert.Empty(page.FindAll("#filter-menu, #task-list, #decisions-more"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Each_filter_is_sent_and_the_one_chip_counts_them_and_opens_them()
    {
        IRenderedComponent<ProjectPage> page = Show();
        Assert.Contains("hidden", page.Find("#decisions-filters").ClassList);

        page.Find("#decisions-filter-chip").Click();
        page.Find("#decisions-text").Input("flat");
        page.Find("#decisions-decider").Change("1");
        page.Find("#decisions-source").Input("hero");

        Assert.DoesNotContain("hidden", page.Find("#decisions-filters").ClassList);
        Assert.Equal("Filter (3)", page.Find("#decisions-filter-chip").TextContent.Trim());
        ProjectDecisionsQuery sent = Server.Sent<IProjectDecisionsService, ProjectDecisionsQuery>(service => service.GetAsync(default!, default))[^1];
        Assert.Equal((DefaultServerAnswers.LAUNCH, "flat", (long?)SARA.Id, "hero"), (sent.ProjectId, sent.Text, sent.DeciderId, sent.Source));
    }

    [Theory]
    [InlineData("en", "No decisions yet.", "No decisions match the filters.")]
    [InlineData("ar", "لا توجد قرارات بعد.", "لا توجد قرارات تطابق عوامل التصفية.")]
    public void An_empty_tab_says_whether_there_are_none_or_none_match(string code, string none, string unmatched)
    {
        UseLanguage(code);
        AnswerDecisions(new ProjectDecisions([], [], false));
        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(none, page.Find("#decisions-empty").TextContent);
        page.Find("#decisions-text").Input("flat");

        Assert.Equal(unmatched, page.Find("#decisions-empty").TextContent);
    }

    [Fact]
    public void Show_more_reads_another_page()
    {
        AnswerDecisions(new ProjectDecisions([PICKED], [SARA], true));
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#decisions-more").Click();

        Assert.Equal(2, Server.Sent<IProjectDecisionsService, ProjectDecisionsQuery>(service => service.GetAsync(default!, default))[^1].Pages);
    }

    [Fact]
    public async Task A_change_to_the_project_shows_on_the_open_tab()
    {
        IRenderedComponent<ProjectPage> page = Show();
        AnswerDecisions(new ProjectDecisions([DECLINED], [SARA], false));

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        page.WaitForAssertion(() => Assert.Equal(["project-decision-2"], page.FindAll(".decision-table tbody tr").Select(row => row.Id)));
    }

    [Fact]
    public void A_refused_filter_says_why()
    {
        IRenderedComponent<ProjectPage> page = Show();
        Server.Refuse<IProjectDecisionsService, ProjectDecisions>(service => service.GetAsync(default!, default), Refusal.SearchTooLong);

        page.Find("#decisions-text").Input("x");

        Assert.NotEmpty(page.FindAll("#project-decisions [role=alert]"));
    }

    [Theory]
    [InlineData("en", "Decisions", "All decisions", "Picked", "No decisions yet.")]
    [InlineData("ar", "القرارات", "كل القرارات", "مُختار", "لا توجد قرارات بعد.")]
    public void The_Overview_shows_the_latest_Decisions_linking_to_the_tab(string code, string heading, string all, string picked, string none)
    {
        UseLanguage(code);
        AnswerOverview(DefaultServerAnswers.LAUNCH_OVERVIEW with { Decisions = [PICKED] });
        IRenderedComponent<ProjectPage> page = Show(ProjectLink.OVERVIEW_VIEW);

        Assert.Equal(heading, page.Find("#project-decisions-card h2").TextContent.Trim());
        Assert.Contains("Which style?", page.Find("#latest-decisions").TextContent);
        Assert.Equal(picked, page.Find("#latest-decisions .decision-tag").TextContent.Trim());
        Assert.Equal((all, ProjectLink.DecisionsPathOf(DefaultServerAnswers.LAUNCH)), (page.Find("#project-decisions-all").TextContent, page.Find("#project-decisions-all").GetAttribute("href")));
        AssertFitsAPhone(page);

        AnswerOverview(DefaultServerAnswers.LAUNCH_OVERVIEW);
        Assert.Equal(none, Show(ProjectLink.OVERVIEW_VIEW).Find("#project-decisions-card p").TextContent);
    }

    private void AnswerDecisions(ProjectDecisions decisions) =>
        Server.Answer<IProjectDecisionsService, ProjectDecisions>(service => service.GetAsync(default!, default), decisions);

    private void AnswerOverview(ProjectOverview overview) =>
        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default), overview);

    private IRenderedComponent<ProjectPage> Show(string view = ProjectLink.DECISIONS_VIEW)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"{ProjectLink.PathOf(DefaultServerAnswers.LAUNCH)}?{ProjectLink.VIEW_QUERY}={view}");
        return Render<ProjectPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH));
    }
}
