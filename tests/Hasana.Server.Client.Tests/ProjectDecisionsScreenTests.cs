using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Decisions;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.Reviews;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Layout;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class ProjectDecisionsScreenTests : LocalisedContextBase
{
    private const string FILTER = "decisions-filter";

    private static readonly PersonSummary SARA = new(9, "Sara Nasser", "sara@alnoor.example");

    private static readonly ProjectDecision PICKED = new(1, 31, "Sketch the hero", "Which style?", new DecisionResult(DecisionOutcome.OptionPicked, "Flat", "Ships sooner", null), SARA, DefaultServerAnswers.POSTED);

    private static readonly ProjectDecision DECLINED = new(2, 32, "Add a mascot", "Do we add one?", new DecisionResult(DecisionOutcome.Declined, string.Empty, "No budget", null), SARA, DefaultServerAnswers.POSTED);

    private static readonly ProjectDecision ANSWERED = new(3, 33, "Name the launch", "What do we call it?", new DecisionResult(DecisionOutcome.Answered, "Dawn", string.Empty, null), SARA, DefaultServerAnswers.POSTED);

    private readonly StubBrowserElements _elements = new();

    private readonly StubChangeFeed _feed = new();

    private readonly Microsoft.Extensions.Time.Testing.FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);

    private BunitNavigationManager Navigation => Services.GetRequiredService<BunitNavigationManager>();

    public ProjectDecisionsScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<TimeProvider>(_clock);
        AnswerDecisions(Listed([PICKED, DECLINED]));
    }

    [Theory]
    [InlineData("en", "Decisions", "What|Decider|Date|Source task|Outcome", "Picked", "Decided", "Declined", "Proposal declined", "Filter")]
    [InlineData("ar", "القرارات", "القرار|صاحب القرار|التاريخ|المهمة المصدر|النتيجة", "مُختار", "محسوم", "مرفوض", "رُفض المقترح", "تصفية")]
    public void The_tab_lists_each_Decision_with_its_tag_and_filters_in_the_interface_language(
        string code, string tab, string columns, string picked, string decided, string declined, string proposal, string chip)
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
        Assert.Equal(chip, page.Find("#decisions-filter-button").TextContent.Trim());
        Assert.False(string.IsNullOrEmpty(page.Find("#decisions-text").GetAttribute("placeholder")));
        Assert.Empty(page.FindAll("#filter-menu, #task-list, #decisions-more"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Asked on a task", "Recorded", "Decider: Sara Nasser")]
    [InlineData("ar", "طُلب في مهمة", "مسجَّل", "صاحب القرار: Sara Nasser")]
    public void The_filter_offers_who_decided_and_where_from_and_each_filter_is_sent(string code, string asked, string recorded, string chip)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Show();
        Assert.Equal(["Sara Nasser"], page.OpenFilter($"{FILTER}-decider"));
        page.Find($"#{FILTER}-button").Click();
        Assert.Equal([asked, recorded], page.OpenFilter($"{FILTER}-origin"));
        page.Find($"#{FILTER}-button").Click();

        page.PickFilter($"{FILTER}-decider", "Sara Nasser");
        page.PickFilter($"{FILTER}-origin", recorded);
        page.Find("#decisions-text").Input("flat");
        _clock.Advance(TimeSpan.FromSeconds(1));

        page.WaitForAssertion(() => Assert.Equal("flat", Sent()[^1].Text));
        ProjectDecisionsQuery sent = Sent()[^1];
        Assert.Equal((DefaultServerAnswers.LAUNCH, DecisionOrigin.Recorded), (sent.ProjectId, sent.Origin));
        Assert.Equal([SARA.Id], sent.DeciderIds);
        Assert.Equal(chip, page.FilterChips(FILTER)[0]);

        page.Find($"#{FILTER}-clear").Click();
        Assert.Equal((0, null), (Sent()[^1].DeciderIds.Count, Sent()[^1].Origin));
        AssertFitsAPhone(page);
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

        page.WaitForAssertion(() => Assert.StartsWith(unmatched, page.Find("#decisions-empty").TextContent, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("en", "Recorded")]
    [InlineData("ar", "مسجَّل")]
    public void The_filters_are_kept_in_the_address_beside_the_open_task(string code, string recorded)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Show();
        page.Find("#project-decision-1 .decision-source").Click();

        page.PickFilter($"{FILTER}-decider", "Sara Nasser");
        page.PickFilter($"{FILTER}-origin", recorded);
        page.Find("#decisions-text").Input("bulk 3");
        _clock.Advance(TimeSpan.FromSeconds(1));

        page.WaitForAssertion(() => Assert.EndsWith("?view=decisions&task=31&decider=9&origin=Recorded&text=bulk%203", Navigation.Uri, StringComparison.Ordinal));
        Assert.True(Navigation.History.First().Options.ReplaceHistoryEntry);
        page.Find($"#{FILTER}-clear").Click();
        Assert.EndsWith("?view=decisions&task=31", Navigation.Uri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Unknown person")]
    [InlineData("ar", "شخص غير معروف")]
    public void An_address_with_filters_opens_the_tab_narrowed_and_a_step_back_restores_them(string code, string unknown)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Show($"{ProjectLink.DECISIONS_VIEW}&text=flat&decider=9&decider=404&decider=x&origin=Request");

        ProjectDecisionsQuery sent = Assert.Single(Sent());
        Assert.Equal(("flat", (DecisionOrigin?)DecisionOrigin.Request), (sent.Text, sent.Origin));
        Assert.Equal([9L, 404L], sent.DeciderIds);
        Assert.Equal("flat", page.Find("#decisions-text").GetAttribute("value"));
        Assert.Contains(unknown, page.FilterChips(FILTER)[0]);

        Navigation.NavigateTo($"{ProjectLink.PathOf(DefaultServerAnswers.LAUNCH)}?{ProjectLink.VIEW_QUERY}={ProjectLink.DECISIONS_VIEW}&text=dawn&origin=nowhere");

        page.WaitForAssertion(() => Assert.Equal(("dawn", null, 0), (Sent()[^1].Text, Sent()[^1].Origin, Sent()[^1].DeciderIds.Count)));
        Assert.Equal("dawn", page.Find("#decisions-text").GetAttribute("value"));
    }

    [Theory]
    [InlineData("en", false, "Decider: Picked person 1")]
    [InlineData("ar", false, "صاحب القرار: الشخص المختار 1")]
    [InlineData("en", true, "Decider: Picked person 1")]
    [InlineData("ar", true, "صاحب القرار: الشخص المختار 1")]
    public void An_address_with_filters_shows_them_to_clear_before_the_first_read_answers_or_once_it_is_refused(string code, bool isRefused, string chip)
    {
        UseLanguage(code);
        if (isRefused)
            Server.Refuse<IProjectDecisionsService, ProjectDecisions>(service => service.GetAsync(default!, default), Refusal.UnknownProject);
        else
            Server.Hold<IProjectDecisionsService, ProjectDecisions>(service => service.GetAsync(default!, default));

        IRenderedComponent<ProjectPage> page = Show($"{ProjectLink.DECISIONS_VIEW}&decider={SARA.Id}");

        Assert.Equal([chip], page.FilterChips(FILTER));
        AssertFitsAPhone(page);
        AnswerDecisions(Listed([PICKED]));
        page.Find($"#{FILTER}-clear").Click();
        Assert.EndsWith("?view=decisions", Navigation.Uri, StringComparison.Ordinal);
        Assert.Empty(page.FilterChips(FILTER));
        page.WaitForAssertion(() => Assert.Single(page.FindAll("#project-decision-1")));
    }

    [Fact]
    public async Task Narrowing_the_list_keeps_what_is_unsaved_and_leaving_the_tab_asks_first()
    {
        IRenderedComponent<OfflineGate> gate = Render<OfflineGate>(parameters => parameters
            .AddChildContent<LeaveUnsaved>(words => words.Add(shown => shown.IsUnsaved, () => true))
            .AddChildContent<ProjectDecisionsTab>(tab => tab.Add(shown => shown.ProjectId, DefaultServerAnswers.LAUNCH).Add(shown => shown.Detail, DefaultServerAnswers.LAUNCH_DETAIL)));

        await gate.InvokeAsync(() => Navigation.NavigateTo("/?text=flat&decider=9"));
        Assert.EndsWith("/?text=flat&decider=9", Navigation.Uri, StringComparison.Ordinal);
        await gate.InvokeAsync(() => Navigation.NavigateTo("/?text=flat&task=31"));

        Assert.EndsWith("/?text=flat&decider=9", Navigation.Uri, StringComparison.Ordinal);
        Assert.Equal(["leave-unsaved-dialog"], _elements.OpenedDialogs);
    }

    [Fact]
    public async Task Another_page_asks_before_a_move_that_changes_a_query_the_tab_uses()
    {
        IRenderedComponent<OfflineGate> gate = Render<OfflineGate>(parameters => parameters.AddChildContent<LeaveUnsaved>(words => words.Add(shown => shown.IsUnsaved, () => true)));

        await gate.InvokeAsync(() => Navigation.NavigateTo("/?text=flat"));

        Assert.DoesNotContain("text=flat", Navigation.Uri, StringComparison.Ordinal);
        Assert.Equal(["leave-unsaved-dialog"], _elements.OpenedDialogs);
    }

    [Fact]
    public void Show_more_reads_another_page()
    {
        AnswerDecisions(Listed([PICKED], true));
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#decisions-more").Click();

        Assert.Equal(2, Sent()[^1].Pages);
    }

    [Theory]
    [InlineData("decisions-more", "decision-list")]
    [InlineData("decisions-superseded-more", "superseded-decisions")]
    [InlineData("decisions-withdrawn-more", "withdrawn-decisions")]
    public void Show_more_moves_focus_to_the_first_row_that_came(string button, string list)
    {
        AnswerDecisions(Page(1));
        IRenderedComponent<ProjectPage> page = Show();
        AnswerDecisions(Page(2));

        page.Find($"#{button}").Click();

        page.WaitForAssertion(() => Assert.Equal([(list, 1)], _elements.FocusedRows));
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
    [InlineData("en", "Decisions", "All decisions", "Picked")]
    [InlineData("ar", "القرارات", "كل القرارات", "مُختار")]
    public void The_Overview_shows_the_latest_Decisions_linking_to_the_tab_and_nothing_where_there_are_none(string code, string heading, string all, string picked)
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
        Assert.Empty(Show(ProjectLink.OVERVIEW_VIEW).FindAll("#project-decisions-card"));
    }

    /// <summary>Every list with <paramref name="count" /> rows and more to come.</summary>
    private static ProjectDecisions Page(int count)
    {
        List<ProjectDecisionEntry> asked = new[] { PICKED, DECLINED }.Take(count).Select(ProjectDecisionEntry.From).ToList();
        List<RecordedDecisionSummary> withdrawn = Enumerable.Range(5, count)
            .Select(id => new RecordedDecisionSummary(id, DefaultServerAnswers.LAUNCH, "Ship in May", new DateOnly(2026, 12, 7), []) { WithdrawnAt = DateTimeOffset.UnixEpoch })
            .ToList();
        return Listed([]) with { Items = asked, HasMore = true, Superseded = new(asked, 3, true), Withdrawn = new(withdrawn, 3, true) };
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
