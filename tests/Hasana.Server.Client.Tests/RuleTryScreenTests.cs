using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Search;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Pages;

namespace Hasana.Server.Client.Tests;

/// <summary>Trying a Rule on a task where it is made.</summary>
public sealed class RuleTryScreenTests : RuleScreenContextBase
{
    private const long SORT = 81;
    private const long POSTER = 7;

    private static readonly RuleEffect DONE = new(RuleActionKind.SetStatus, null, WorkStatus.Done);

    /// <summary>An action, then If (Red) with If (Poster) in it, and Otherwise.</summary>
    private static readonly RuleView SORTING = new(SORT, "Sort", IsOn: true, new RuleTrigger(RuleTriggerKind.AddedToProject, RuleTriggerChoice.Any, null, null), [DONE])
    {
        Branches =
        [
            new RuleBranchView(1, false, Named("Red"), [DONE], [new RuleBranchView(2, false, Named("Poster"), [DONE], []) { Id = IdOf(2) }]) { Id = IdOf(1) },
            new RuleBranchView(3, true, null, [DONE], []) { Id = IdOf(3) },
        ],
    };

    public RuleTryScreenTests()
    {
        Answer(SORTING);
        Server.Answer<IRuleTrialService, IReadOnlyList<SearchSuggestion>>(service => service.FindTasksAsync(default!, default), [new SearchSuggestion(POSTER, "Red poster", "Launch")]);
        Tell(new RuleTrial(RuleTrialOutcome.Passed, [IdOf(1), IdOf(2)], DidMatchNone: false));
    }

    [Theory]
    [InlineData("en", "Try it on a task", "Passes", "Taken", "Runs", "The steps marked “Runs” would run.")]
    [InlineData("ar", "جرّبها على مهمة", "مستوفى", "تسلكه المهمة", "تعمل", "ستعمل الخطوات المعلَّمة بكلمة «تعمل».")]
    public async Task The_steps_that_would_run_say_so_in_words_and_the_rest_are_dimmed(string code, string tries, string passes, string taken, string runs, string answer)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = Show();
        Assert.Contains(tries, page.Find("#rule-try-task").TextContent, StringComparison.Ordinal);
        await page.Find("#rule-branch-fold-1").ClickAsync();

        await PickAsync(page);

        Assert.Equal(answer, page.Find("#rule-try-answer[role=status]").TextContent);
        Assert.Equal(
            [("rule-conditions", passes), ("rule-action-0", runs), ("rule-branch-1", taken), ("rule-action-1", runs), ("rule-branch-2", taken), ("rule-action-2", runs)],
            page.FindAll(".rule-step.is-run .rule-step-words").Select(step => (step.Id!, step.QuerySelector(".rule-step-mark")!.TextContent)));
        Assert.Equal(["rule-branch-3", "rule-action-3"], page.FindAll(".rule-step.is-passed-over .rule-step-words").Select(step => step.Id));
        AssertFitsAPhone(page);

        await page.Find("#rule-try-stop").ClickAsync();
        Assert.Empty(page.FindAll(".is-run, .is-passed-over, #rule-try-stop, #rule-try-limits"));
        await PickAsync(page);
        Assert.Equal(answer, page.Find("#rule-try-answer").TextContent);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task Each_change_is_tried_again_unsaved_and_trying_changes_nothing(string code)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = Show();
        await page.Find("#rule-try-task").ClickAsync();
        await page.Find("#rule-try-task-search").InputAsync("red");
        await PickAsync(page, isOpen: true);
        Navigation.NavigateTo("/projects/1/rules/81?tab=x");
        Assert.EndsWith("?tab=x", Navigation.Uri, StringComparison.Ordinal);
        TaskCompletionSource<RuleTrial> held = Server.HoldNext<IRuleTrialService, RuleTrial>(service => service.FindRouteAsync(default!, default));

        await page.Find("#rule-branch-menu-1-button").ClickAsync();
        Task removing = page.Find("#rule-branch-remove-1").ClickAsync();

        page.WaitForAssertion(() => Assert.Equal(2, Tried().Count));
        Assert.Empty(page.FindAll(".is-run, .is-passed-over"));
        Assert.Empty(Tried()[^1].Rule.Branches);
        held.SetResult(new RuleTrial(RuleTrialOutcome.Passed, [], DidMatchNone: false));
        await removing;
        page.WaitForAssertion(() => Assert.Equal(["rule-conditions", "rule-action-0"], page.FindAll(".is-run .rule-step-words").Select(step => step.Id)));
        Assert.Empty(Server.Sent<IRuleService, RuleForm>(service => service.SaveRuleAsync(default!, default)));
    }

    [Theory]
    [InlineData("en", RuleTrialOutcome.NotPassed, 8, "Nothing runs: the task does not pass “Only if”.")]
    [InlineData("ar", RuleTrialOutcome.NotPassed, 8, "لا يعمل شيء: لا تستوفي المهمة شرط «فقط إذا».")]
    [InlineData("en", RuleTrialOutcome.Unfinished, 0, "Finish the conditions first: something in them is still to be chosen.")]
    [InlineData("ar", RuleTrialOutcome.Unfinished, 0, "أكمل الشروط أولًا: ما زال فيها ما لم يُختر.")]
    [InlineData("en", RuleTrialOutcome.Gone, 0, "A condition names something that is gone or that you can’t see, so the rule cannot be tried.")]
    [InlineData("ar", RuleTrialOutcome.Gone, 0, "يذكر أحد الشروط شيئًا لم يعد موجودًا أو لا يمكنك رؤيته، لذا تتعذر تجربة القاعدة.")]
    [InlineData("en", RuleTrialOutcome.Hidden, 0, "A condition asks for a private field that you can’t see, so the rule cannot be tried.")]
    [InlineData("ar", RuleTrialOutcome.Hidden, 0, "يسأل أحد الشروط عن حقل خاص لا يمكنك رؤيته، لذا تتعذر تجربة القاعدة.")]
    [InlineData("en", RuleTrialOutcome.NotAbout, 0, "The rule is not about this task as it is now. Pick another task.")]
    [InlineData("ar", RuleTrialOutcome.NotAbout, 0, "لا تخص القاعدة هذه المهمة بوضعها الحالي. اختر مهمة أخرى.")]
    public async Task Why_no_step_would_run_is_told(string code, RuleTrialOutcome outcome, int dimmed, string answer)
    {
        UseLanguage(code);
        Tell(RuleTrial.Without(outcome));
        IRenderedComponent<RulePage> page = Show();

        await PickAsync(page);

        Assert.Equal(answer, page.Find("#rule-try-answer").TextContent);
        Assert.Equal((0, dimmed), (page.FindAll(".is-run").Count, page.FindAll(".is-passed-over").Count));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "No branch matches, so nothing runs.", "The steps marked “Runs” would run. No branch matches after them, so nothing more does.", "The task takes a branch without actions, so nothing runs.")]
    [InlineData("ar", "لا يطابق أي فرع، فلا يعمل شيء.", "ستعمل الخطوات المعلَّمة بكلمة «تعمل». ولا يطابق أي فرع بعدها، فلا يعمل شيء آخر.", "تسلك المهمة فرعًا بلا إجراءات، فلا يعمل شيء.")]
    public async Task A_task_no_branch_matches_and_a_branch_without_actions_are_told(string code, string none, string noMore, string nothing)
    {
        UseLanguage(code);
        RuleTrial unmatched = new(RuleTrialOutcome.Passed, [], DidMatchNone: true);
        RuleView empty = SORTING with { Actions = [], Branches = [SORTING.Branches[0] with { Actions = [] }] };

        Assert.Equal(noMore, await AnswerAsync(SORTING, unmatched));
        Assert.Equal(none, await AnswerAsync(empty, unmatched));
        Assert.Equal(nothing, await AnswerAsync(empty, new RuleTrial(RuleTrialOutcome.Passed, [IdOf(1)], DidMatchNone: false)));

        async Task<string> AnswerAsync(RuleView rule, RuleTrial trial)
        {
            Answer(rule);
            Tell(trial);
            IRenderedComponent<RulePage> page = Show();
            await PickAsync(page);
            return page.Find("#rule-try-answer").TextContent;
        }
    }

    [Theory]
    [InlineData("en", "There are no tasks to try it on.")]
    [InlineData("ar", "لا توجد مهام لتجربتها عليها.")]
    public async Task No_task_to_pick_and_a_task_gone_since_are_told(string code, string none)
    {
        UseLanguage(code);
        Server.Refuse<IRuleTrialService, RuleTrial>(service => service.FindRouteAsync(default!, default), Refusal.UnknownTask);
        IRenderedComponent<RulePage> page = Show();
        await PickAsync(page);
        page.WaitForAssertion(() => Assert.Single(page.FindAll("#rule-try [role=alert]")));
        Assert.Empty(page.FindAll(".is-run, .is-passed-over"));

        Server.Answer<IRuleTrialService, IReadOnlyList<SearchSuggestion>>(service => service.FindTasksAsync(default!, default), []);
        await page.Find("#rule-try-task").ClickAsync();

        Assert.Equal(none, page.WaitForElement("#rule-try-task-empty").TextContent);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task Stopping_takes_away_what_the_try_was_refused_for(string code)
    {
        UseLanguage(code);
        Server.Refuse<IRuleTrialService, RuleTrial>(service => service.FindRouteAsync(default!, default), Refusal.UnknownTask);
        IRenderedComponent<RulePage> page = Show();
        await PickAsync(page);
        Assert.NotEmpty(page.FindAll("#rule-try [role=alert]"));

        await page.Find("#rule-try-stop").ClickAsync();

        Assert.Empty(page.FindAll("#rule-try [role=alert]"));
        Tell(new RuleTrial(RuleTrialOutcome.Passed, [IdOf(1)], DidMatchNone: false));
        await PickAsync(page);
        Assert.NotEmpty(page.FindAll(".is-run"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task A_try_stopped_while_it_is_read_tells_nothing_when_it_is_refused_later(string code)
    {
        UseLanguage(code);
        TaskCompletionSource<RuleTrial> held = Server.HoldNext<IRuleTrialService, RuleTrial>(service => service.FindRouteAsync(default!, default));
        IRenderedComponent<RulePage> page = Show();
        Task picking = PickAsync(page);
        page.WaitForAssertion(() => Assert.Single(Tried()));

        await page.WaitForElement("#rule-try-stop").ClickAsync();
        held.SetException(new RefusedException(Refusal.UnknownTask));
        await picking;

        Assert.Empty(page.FindAll("#rule-try [role=alert], #rule-try-stop"));
        await PickAsync(page);
        Assert.NotEmpty(page.FindAll(".is-run"));
    }

    [Theory]
    [InlineData("en", "There is no connection, so this is not possible now.", "No task the rule can be about matches")]
    [InlineData("ar", "لا يوجد اتصال، فلا يمكن فعل هذا الآن.", "لا توجد مهمة تخصها القاعدة وتطابق")]
    public async Task A_search_for_a_task_that_is_refused_says_why_and_one_that_finds_none_says_only_that(string code, string refused, string none)
    {
        UseLanguage(code);
        Server.Refuse<IRuleTrialService, IReadOnlyList<SearchSuggestion>>(service => service.FindTasksAsync(default!, default), Refusal.NoConnection);
        IRenderedComponent<RulePage> page = Show();

        await page.Find("#rule-try-task").ClickAsync();

        Assert.Equal(refused, page.WaitForElement("#rule-try-task-none").TextContent);
        Assert.Empty(page.FindAll("#rule-try-task-empty"));
        await page.Find("#rule-try-task-search").InputAsync("blue");
        Assert.Equal(refused, page.Find("#rule-try-task-none").TextContent);

        Server.Answer<IRuleTrialService, IReadOnlyList<SearchSuggestion>>(service => service.FindTasksAsync(default!, default), []);
        await page.Find("#rule-try-task-search").InputAsync("green");
        page.WaitForAssertion(() => Assert.StartsWith(none, page.Find("#rule-try-task-none").TextContent, StringComparison.Ordinal));
        Assert.Contains("green", page.Find("#rule-try-task-none").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task Letting_other_rules_set_it_off_is_tried_again(string code)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = Show();
        await PickAsync(page);

        await page.Find("#rule-chained").ChangeAsync(true);

        page.WaitForAssertion(() => Assert.Equal([false, true], Tried().Select(form => form.Rule.CanBeSetOffByRules)));
        await page.Find("#rule-try-task").ClickAsync();
        Assert.True(Server.Sent<IRuleTrialService, RuleTaskQuery>(service => service.FindTasksAsync(default!, default))[^1].CanBeSetOffByRules);
    }

    [Theory]
    [InlineData("en", "Does not apply")]
    [InlineData("ar", "خارج مسار المهمة")]
    public async Task A_step_the_task_does_not_get_to_says_so_to_a_screen_reader(string code, string passedOver)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = Show();

        await PickAsync(page);

        Assert.Equal([passedOver, passedOver], page.FindAll(".rule-step.is-passed-over .rule-step-order .sr-only").Select(words => words.TextContent));
        Assert.Empty(page.FindAll(".rule-step.is-run .sr-only.rule-step-mark"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_template_does_not_offer_it(string code)
    {
        UseLanguage(code);
        ProjectRules rules = new(RuleHolder.OfProject(0), "Launches", CanChange: true, IsPaused: false, RuleChoices.NONE, [SORTING]);
        Server.Answer<IProjectTemplatePartService, ProjectRules>(service => service.GetRulesAsync(0, default), rules);
        Server.Answer<IProjectTemplatePartService, RuleChoices>(service => service.GetRuleChoicesAsync(0, null, default), rules.Choices);

        IRenderedComponent<RulePage> page = Render<RulePage>(parameters => parameters.Add(rule => rule.TemplateId, 5).Add(rule => rule.RuleId, SORT));

        Assert.NotEmpty(page.FindAll("#rule-steps"));
        Assert.Empty(page.FindAll("#rule-try"));
    }

    private static Guid IdOf(int position) => new(position, 0, 0, [0, 0, 0, 0, 0, 0, 0, 0]);

    private static FilterGroup Named(string word) => new() { Conditions = [new FilterCondition { Field = FilterField.Name, Operator = FilterOperator.Contains, Values = [word] }] };

    /// <summary>Picks the task that is offered.</summary>
    private static async Task PickAsync(IRenderedComponent<RulePage> page, bool isOpen = false)
    {
        if (!isOpen)
            await page.Find("#rule-try-task").ClickAsync();

        await page.WaitForElement("#rule-try-task-options button").ClickAsync();
    }

    private IReadOnlyList<RuleTrialForm> Tried() => Server.Sent<IRuleTrialService, RuleTrialForm>(service => service.FindRouteAsync(default!, default));

    private void Tell(RuleTrial trial) => Server.Answer<IRuleTrialService, RuleTrial>(service => service.FindRouteAsync(default!, default), trial);

    private void Answer(RuleView rule)
    {
        Server.Answer<IRuleService, ProjectRules>(service => service.GetRulesAsync(0, default), new ProjectRules(RuleHolder.OfProject(DefaultServerAnswers.LAUNCH), "Launch", CanChange: true, IsPaused: false, RuleChoices.NONE, [rule]));
        Server.Answer<IRuleService, RuleChoices>(service => service.GetRuleChoicesAsync(0, null, default), RuleChoices.NONE);
    }

    private IRenderedComponent<RulePage> Show() => Render<RulePage>(parameters => parameters.Add(rule => rule.ProjectId, DefaultServerAnswers.LAUNCH).Add(rule => rule.RuleId, SORT));
}
