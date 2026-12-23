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

    private static readonly ProjectDecision PICKED = new(1, 31, "Sketch the hero", "Which style?", new DecisionResult(DecisionOutcome.OptionPicked, "Flat", "Ships sooner", null), SARA, DefaultServerAnswers.POSTED);

    private static readonly ProjectDecision DECLINED = new(2, 32, "Add a mascot", "Do we add one?", new DecisionResult(DecisionOutcome.Declined, string.Empty, "No budget", null), SARA, DefaultServerAnswers.POSTED);

    private static readonly ProjectDecision ANSWERED = new(3, 33, "Name the launch", "What do we call it?", new DecisionResult(DecisionOutcome.Answered, "Dawn", string.Empty, null), SARA, DefaultServerAnswers.POSTED);

    private readonly StubChangeFeed _feed = new();

    private readonly Microsoft.Extensions.Time.Testing.FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);

    public ProjectDecisionsScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<TimeProvider>(_clock);
        AnswerDecisions(Listed([PICKED, DECLINED]));
    }

    [Theory]
    [InlineData("en", "Decisions", "What|Decider|Date|Source task|Outcome", "Picked", "Decided", "Declined", "Proposal declined", "Filter", "Search what and why", "Any decider", "Source task")]
    [InlineData("ar", "القرارات", "القرار|صاحب القرار|التاريخ|المهمة المصدر|النتيجة", "مُختار", "محسوم", "مرفوض", "رُفض المقترح", "تصفية", "ابحث في القرارات وأسبابها", "كل أصحاب القرار", "المهمة المصدر")]
    public void The_tab_lists_each_Decision_with_its_tag_and_filters_in_the_interface_language(
        string code, string tab, string columns, string picked, string decided, string declined, string proposal, string chip, string search, string anyone, string source)
    {
        UseLanguage(code);
        AnswerDecisions(Listed([PICKED, ANSWERED, DECLINED]));

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(tab, page.Find("#view-decisions").TextContent);
        Assert.Equal("true", page.Find("#view-decisions").GetAttribute("aria-selected"));
        Assert.Equal(columns.Split('|'), page.FindAll(".decision-table .item-table-head > *").Select(column => column.TextContent));
        Assert.Equal([picked, decided, declined], page.FindAll(".decision-table .decision-tag").Select(tag => tag.TextContent.Trim()));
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
        Assert.DoesNotContain("is-open", page.Find("#decisions-filters").ClassList);

        page.Find("#decisions-filter-chip").Click();
        page.Find("#decisions-text").Input("flat");
        page.Find("#decisions-decider").Change("1");
        page.Find("#decisions-source").Input("hero");
        _clock.Advance(TimeSpan.FromSeconds(1));

        Assert.Contains("is-open", page.Find("#decisions-filters").ClassList);
        Assert.Equal("Filters: 3", page.Find("#decisions-filter-chip").TextContent.Trim());
        page.WaitForAssertion(() => Assert.Equal("hero", Sent()[^1].Source));
        ProjectDecisionsQuery sent = Sent()[^1];
        Assert.Equal((DefaultServerAnswers.LAUNCH, "flat", (long?)SARA.Id, "hero"), (sent.ProjectId, sent.Text, sent.DeciderId, sent.Source));
    }

    [Theory]
    [InlineData("en", "No decisions yet.", "No decisions match the filters.")]
    [InlineData("ar", "لا توجد قرارات بعد.", "لا توجد قرارات تطابق عامل التصفية.")]
    public void An_empty_tab_says_whether_there_are_none_or_none_match(string code, string none, string unmatched)
    {
        UseLanguage(code);
        AnswerDecisions(Listed([]));
        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(none, page.Find("#decisions-empty").TextContent);
        Assert.Empty(page.FindAll("#decisions-text"));

        AnswerDecisions(Listed([PICKED]));
        page = Show();
        AnswerDecisions(Listed([]));
        page.Find("#decisions-text").Input("flat");
        _clock.Advance(TimeSpan.FromSeconds(1));

        page.WaitForAssertion(() => Assert.Equal(unmatched, page.Find("#decisions-empty").TextContent));
    }

    [Fact]
    public void Show_more_reads_another_page()
    {
        AnswerDecisions(Listed([PICKED], true));
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#decisions-more").Click();

        Assert.Equal(2, Sent()[^1].Pages);
    }

    [Fact]
    public void Typing_reads_once_it_pauses()
    {
        IRenderedComponent<ProjectPage> page = Show();
        int reads = Sent().Count;

        page.Find("#decisions-text").Input("f");
        page.Find("#decisions-text").Input("flat");
        Assert.Equal(reads, Sent().Count);
        _clock.Advance(TimeSpan.FromSeconds(1));

        page.WaitForAssertion(() => Assert.Equal((reads + 1, "flat"), (Sent().Count, Sent()[^1].Text)));
    }

    [Fact]
    public void Opening_a_task_reads_the_Decisions_no_further()
    {
        IRenderedComponent<ProjectPage> page = Show();
        int reads = Sent().Count;

        page.Find("#project-decision-1 .decision-source").Click();

        Assert.Equal(reads, Sent().Count);
    }

    [Theory]
    [InlineData("en", "Not this year")]
    [InlineData("ar", "Not this year")]
    public void A_declined_proposal_uses_the_Review_types_own_word(string code, string word)
    {
        UseLanguage(code);
        ProjectDecision declined = DECLINED with { Result = DECLINED.Result with { Names = new DecisionNames { Declined = word } } };
        AnswerDecisions(Listed([declined]));
        AnswerOverview(DefaultServerAnswers.LAUNCH_OVERVIEW with { Decisions = [ProjectDecisionEntry.From(declined)] });

        Assert.Contains(word, Show().Find("#project-decision-2").TextContent);
        Assert.Contains(word, Show(ProjectLink.OVERVIEW_VIEW).Find("#latest-decisions").TextContent);
    }

    [Fact]
    public async Task A_change_to_the_project_shows_on_the_open_tab()
    {
        IRenderedComponent<ProjectPage> page = Show();
        AnswerDecisions(Listed([DECLINED]));

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        page.WaitForAssertion(() => Assert.Equal(["project-decision-2"], page.FindAll(".decision-table .list-row").Select(row => row.Id)));
    }

    [Fact]
    public void A_refused_filter_says_why()
    {
        IRenderedComponent<ProjectPage> page = Show();
        Server.Refuse<IProjectDecisionsService, ProjectDecisions>(service => service.GetAsync(default!, default), Refusal.SearchTooLong);

        page.Find("#decisions-text").Input("x");
        _clock.Advance(TimeSpan.FromSeconds(1));

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#project-decisions [role=alert]")));
    }

    [Theory]
    [InlineData("en", "Decisions", "All decisions", "Picked", "No decisions yet.")]
    [InlineData("ar", "القرارات", "كل القرارات", "مُختار", "لا توجد قرارات بعد.")]
    public void The_Overview_shows_the_latest_Decisions_linking_to_the_tab(string code, string heading, string all, string picked, string none)
    {
        UseLanguage(code);
        AnswerOverview(DefaultServerAnswers.LAUNCH_OVERVIEW with { Decisions = [ProjectDecisionEntry.From(PICKED)] });
        IRenderedComponent<ProjectPage> page = Show(ProjectLink.OVERVIEW_VIEW);

        Assert.Equal(heading, page.Find("#project-decisions-card h2").TextContent.Trim());
        Assert.Contains("Which style?", page.Find("#latest-decisions").TextContent);
        Assert.Equal(picked, page.Find("#latest-decisions .decision-tag").TextContent.Trim());
        Assert.Equal((all, ProjectLink.DecisionsPathOf(DefaultServerAnswers.LAUNCH)), (page.Find("#project-decisions-all").TextContent, page.Find("#project-decisions-all").GetAttribute("href")));
        AssertFitsAPhone(page);

        AnswerOverview(DefaultServerAnswers.LAUNCH_OVERVIEW);
        Assert.Equal(none, Show(ProjectLink.OVERVIEW_VIEW).Find("#project-decisions-card p").TextContent);
    }

    private static ProjectDecisions Listed(IReadOnlyList<ProjectDecision> asked, bool hasMore = false) =>
        new(asked.Select(ProjectDecisionEntry.From).ToList(), asked.Select(decision => decision.Decider).Distinct().ToList(), hasMore, CanRecord: false, new([], 0, false), new([], 0, false));

    private IReadOnlyList<ProjectDecisionsQuery> Sent() =>
        Server.Sent<IProjectDecisionsService, ProjectDecisionsQuery>(service => service.GetAsync(default!, default));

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
