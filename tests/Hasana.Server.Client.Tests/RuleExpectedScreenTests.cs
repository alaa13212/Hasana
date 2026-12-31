using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Rules;
using Hasana.Application.Search;
using Hasana.Application.Teams;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Pages;

namespace Hasana.Server.Client.Tests;

/// <summary>The Expected deliverables a Rule adds and waits for, on the Rules pages.</summary>
public sealed class RuleExpectedScreenTests : RuleScreenContextBase
{
    private const long RULE = 81;
    private const long POSTER = 7;
    private const long FIGMA = 31;
    private const long PROOF = 32;
    private const long SAMI = 42;
    private const long DINA = 43;
    private const string LIST = "#rule-action-expected";
    private const string DIALOG = "#rule-action-expected-item";

    private static readonly DeliverableKindView DESIGN = new(FIGMA, 51, "Art", "Figma file", DeliverableCarries.Link, string.Empty, DeliverableIcon.Design, true, true);

    private static readonly RuleChoices CHOICES = RuleChoices.NONE with
    {
        Teams = [new FilterChoice(51, "Art")],
        Expected = new ExpectedDeliverableOptions([DESIGN], [new PersonSummary(SAMI, "سامي ناصر", string.Empty)], [new TeamSummary(51, "Art", null, TeamRights.NONE)]) { CanNameAsker = true },
    };

    private static readonly RuleEffect EXPECTS = Expecting(
        new ExpectedDeliverableValues(FIGMA, "Hero", "Three sizes", ExpectedApprover.Person(SAMI)),
        new ExpectedDeliverableValues(FIGMA, string.Empty, string.Empty, ExpectedApprover.ASKER),
        new ExpectedDeliverableValues(null, "Copy", string.Empty, null));

    [Theory]
    [InlineData("en", "Add expected deliverables: “Hero” (“Figma file”, approved by سامي ناصر), “Figma file” (approved by whoever asks for the task), “Copy”", "Everything expected of a task is delivered")]
    [InlineData("ar", "أضف مُخرَجات مطلوبة: «Hero» («Figma file»، بموافقة سامي ناصر)، «Figma file» (بموافقة من يطلب المهمة)، «Copy»", "تُسلَّم كل المُخرَجات المطلوبة في مهمة")]
    public void The_list_tells_what_the_rule_adds_and_waits_for(string code, string does, string starts)
    {
        UseLanguage(code);
        Answer(EXPECTS);

        IRenderedComponent<ProjectRulesPage> page = Render<ProjectRulesPage>(parameters => parameters.Add(rules => rules.ProjectId, DefaultServerAnswers.LAUNCH));

        Assert.Equal(does, page.Find("#rules .rule-does > p").TextContent);
        Assert.Equal(starts, page.Find("#rules .rule-starts > p").TextContent);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Deliverables", "Whoever asks for the task approves it")]
    [InlineData("ar", "المُخرَجات", "بموافقة من يطلب المهمة")]
    public async Task Items_are_added_in_the_dialog_of_a_task_outside_the_form_of_the_rule_and_saved_with_it(string code, string heading, string approver)
    {
        UseLanguage(code);
        Answer();
        IRenderedComponent<RulePage> page = Render<RulePage>(parameters => parameters.Add(rule => rule.ProjectId, DefaultServerAnswers.LAUNCH));
        await page.Find("#rule-name").ChangeAsync("Ask");
        await page.Find("#rule-trigger").ClickAsync();
        await page.Find("#rule-choice-RuleTriggerKindExpectedDeliveredAny").ClickAsync();
        await page.Find("#rule-action-0").ClickAsync();
        await page.Find("#rule-choice-RuleActionKindAddExpected").ClickAsync();
        Assert.Equal(heading, page.Find($"{LIST} > .label").TextContent);

        await page.Find($"{LIST}-add").ClickAsync();
        Assert.Empty(page.FindAll("#rule-builder form"));
        await page.Find($"{DIALOG}-kind-{FIGMA}").ChangeAsync(true);
        await page.Find($"{DIALOG}-note").ChangeAsync("Three sizes");
        await page.Find($"{DIALOG}-approver-asker").ChangeAsync(true);
        await page.Find($"{DIALOG}-form").SubmitAsync();
        Assert.Equal(("Figma file", approver), (page.Find($"{LIST} .expected-name").TextContent, Plain(page.Find($"{LIST} .expected-approver").TextContent)));
        await page.Find($"{LIST}-add").ClickAsync();
        await page.Find($"{DIALOG}-name").ChangeAsync("Copy");
        await page.Find($"{DIALOG}-form").SubmitAsync();
        await page.Find($"{LIST}-add").ClickAsync();
        await page.Find($"{DIALOG}-name").ChangeAsync("Sizes");
        await page.Find($"{DIALOG}-form").SubmitAsync();
        await page.Find($"{LIST}-2-remove").ClickAsync();
        AssertFitsAPhone(page);
        await page.Find("#rule-builder").SubmitAsync();

        RuleForm saved = Saved();
        Assert.Equal(RuleTriggerKind.ExpectedDelivered, saved.Trigger.Kind);
        Assert.Equal([(FIGMA, "", "Three sizes", ExpectedApprover.ASKER), (null, "Copy", "", null)], saved.Actions[0].Expected.Select(item => (item.KindId, item.Name, item.Note, item.Approver)));
    }

    [Theory]
    [InlineData("en", "The kind of deliverable Proof (removed)", "Dina Saleh can no longer approve it, so the rule skips this action until you pick someone else.")]
    [InlineData("ar", "نوع المُخرَج Proof (لم يعد موجودًا)", "لم يعد بإمكان Dina Saleh الموافقة عليه، لذا تتخطى القاعدة هذا الإجراء حتى تختار غيره.")]
    public async Task A_kind_and_an_approver_who_are_gone_are_told_in_red_until_others_are_picked(string code, string kind, string approver)
    {
        UseLanguage(code);
        RulePart action = RulePart.Of(RuleStepKind.Action) with { ActionPosition = 1 };
        Answer([RuleFault.Of(action.About(RuleThing.DeliverableKind, PROOF), (RuleFaultReason.Removed, "Proof")), RuleFault.Of(action.About(RuleThing.Person, DINA), (RuleFaultReason.Deactivated, "Dina Saleh"))],
            Expecting(new ExpectedDeliverableValues(PROOF, "Hero", string.Empty, ExpectedApprover.Person(DINA))));
        IRenderedComponent<RulePage> page = Show();
        Assert.Equal(kind, Plain(page.Find("#rule-faults li").TextContent.Split(':')[1].Trim()));
        Assert.Equal(2, page.FindAll("#rule-action-0 .rule-fault").Count);

        await page.Find("#rule-action-0").ClickAsync();
        Assert.Contains("Dina Saleh", Assert.Single(page.FindAll($"{LIST} .is-gone")).TextContent, StringComparison.Ordinal);
        await page.Find($"{LIST}-0-edit").ClickAsync();
        Assert.True(page.Find($"{DIALOG}-kind-{PROOF}").HasAttribute("checked"));
        Assert.Equal(approver, Plain(page.Find($"{DIALOG}-approver-gone").TextContent));
        await page.Find($"{DIALOG}-kind-{FIGMA}").ChangeAsync(true);
        await page.Find($"{DIALOG}-approver-none").ChangeAsync(true);
        await page.Find($"{DIALOG}-form").SubmitAsync();

        Assert.Empty(page.FindAll("#rule-action-0 .rule-fault"));
        await page.Find("#rule-builder").SubmitAsync();
        Assert.Equal((FIGMA, null), Saved().Actions[0].Expected.Select(item => (item.KindId, item.Approver)).Single());
    }

    [Theory]
    [InlineData("en", "Would add: “Hero”, “link”", "Would add: “Hero”. There is no room for the rest: a task can have at most 20.", "Would add nothing: the task has them all already.", "Would add nothing: a task can have at most 20 expected deliverables.", "Would be skipped: The task is closed, so its expected deliverables stay as they are.")]
    [InlineData("ar", "ستُضاف: «Hero»، «رابط»", "ستُضاف: «Hero». ولا مكان للباقي: لا يمكن أن يزيد العدد في المهمة على 20.", "لن يُضاف شيء: كلها موجودة في المهمة.", "لن يُضاف شيء: لا يمكن أن يزيد عدد المُخرَجات المطلوبة في المهمة على 20.", "سيُتخطى الإجراء: المهمة مغلقة، فتبقى مُخرَجاتها المطلوبة كما هي.")]
    public async Task Trying_the_rule_tells_at_the_action_what_the_task_would_get(string code, string adds, string some, string none, string full, string skipped)
    {
        UseLanguage(code);
        Answer(EXPECTS);
        Server.Answer<IRuleTrialService, IReadOnlyList<SearchSuggestion>>(service => service.FindTasksAsync(default!, default), [new SearchSuggestion(POSTER, "Red poster", "Launch")]);
        ExpectedDeliverableName hero = new("Hero", null);

        Assert.Equal(adds, (await OutcomeAsync(RuleTrialAddition.Of(1, ([hero, new ExpectedDeliverableName(null, DeliverableCarries.Link)], false)))), ignoreCase: true);
        Assert.Equal(some, await OutcomeAsync(RuleTrialAddition.Of(1, ([hero], true))));
        Assert.Equal(none, await OutcomeAsync(RuleTrialAddition.Of(1, ([], false))));
        Assert.Equal(full, await OutcomeAsync(RuleTrialAddition.Of(1, ([], true))));
        Assert.Equal(skipped, await OutcomeAsync(RuleTrialAddition.Skipped(1, Refusal.ClosedTaskExpectedNotChanged)));

        async Task<string> OutcomeAsync(RuleTrialAddition addition)
        {
            Server.Answer<IRuleTrialService, RuleTrial>(service => service.FindRouteAsync(default!, default), new RuleTrial(RuleTrialOutcome.Passed, [], DidMatchNone: false) { Additions = [addition] });
            IRenderedComponent<RulePage> page = Show();
            Assert.Empty(page.FindAll("#rule-action-0-outcome"));
            await page.Find("#rule-try-task").ClickAsync();
            await page.WaitForElement("#rule-try-task-options button").ClickAsync();
            AssertFitsAPhone(page);
            return Plain(page.WaitForElement("#rule-action-0-outcome").TextContent);
        }
    }

    [Theory]
    [InlineData("en", "Everything expected delivered", "Not all were added: a task can have at most 20 expected deliverables.")]
    [InlineData("ar", "سُلِّمت كل المُخرَجات المطلوبة", "لم تُضف كلها: لا يمكن أن يزيد عدد المُخرَجات المطلوبة في المهمة على 20.")]
    public void A_run_tells_what_set_it_off_and_that_there_was_no_room_for_all(string code, string cause, string note)
    {
        UseLanguage(code);
        Answer(EXPECTS);
        RuleRunView run = new(3, DateTimeOffset.UnixEpoch, new RuleRunTask(POSTER, "Red poster", DefaultServerAnswers.LAUNCH, false, true), RuleTriggerKind.ExpectedDelivered, null, [new RuleRunActionView(1, false, EXPECTS, null) { Note = RuleRunNote.ExpectedLimitReached }]);
        Server.Answer<IRuleService, RuleRunList>(service => service.GetRunsAsync(default!, default), new RuleRunList(1, [run], RuleChoices.NONE, new SearchNames([])));
        Navigation.NavigateTo($"/projects/{DefaultServerAnswers.LAUNCH}/rules/{RULE}?tab=runs");

        IRenderedComponent<RulePage> page = Show();

        Assert.Contains(cause, page.Find("#rule-runs .run-cause").TextContent, StringComparison.Ordinal);
        Assert.Equal(note, page.Find("#rule-runs .run-note").TextContent);
        AssertFitsAPhone(page);
    }

    /// <summary>The text without the marks that isolate what a person typed.</summary>
    private static string Plain(string text) => text.Replace("\u2068", string.Empty, StringComparison.Ordinal).Replace("\u2069", string.Empty, StringComparison.Ordinal);

    private static RuleEffect Expecting(params ExpectedDeliverableValues[] items) => RuleEffect.Of(RuleActionKind.AddExpected) with { Expected = RuleExpected.Of(items) };

    private void Answer(params RuleEffect[] effects) => Answer([], effects);

    private void Answer(IReadOnlyList<RuleFault> faults, params RuleEffect[] effects)
    {
        RuleView[] rules = effects.Length == 0 ? [] : [new RuleView(RULE, "Ask", IsOn: true, new RuleTrigger(RuleTriggerKind.ExpectedDelivered, RuleTriggerChoice.Any, null, null), effects) { Faults = faults }];
        Server.Answer<IRuleService, ProjectRules>(service => service.GetRulesAsync(0, default), new ProjectRules(RuleHolder.OfProject(DefaultServerAnswers.LAUNCH), "Launch", CanChange: true, IsPaused: false, CHOICES, rules));
        Server.Answer<IRuleService, RuleChoices>(service => service.GetRuleChoicesAsync(0, null, default), CHOICES);
    }

    private IRenderedComponent<RulePage> Show() => Render<RulePage>(parameters => parameters.Add(rule => rule.ProjectId, DefaultServerAnswers.LAUNCH).Add(rule => rule.RuleId, RULE));
}
