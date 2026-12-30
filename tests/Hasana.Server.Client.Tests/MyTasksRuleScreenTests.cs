using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.MyWork;
using Hasana.Application.Rules;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Tests;

/// <summary>The Rules page a person opens from their My Tasks and the page a Rule of it is made on.</summary>
public sealed class MyTasksRuleScreenTests : RuleScreenContextBase
{
    private const long TODAY = 5;
    private const long LATER = 6;
    private const long NOTE = 61;

    private static readonly SignedInPerson ME = new(1, "Huda", IsWorkspaceAdmin: false, HasLetterShortcuts: true);

    private static readonly RuleChoices CHOICES = new([new RuleSection(TODAY, "Today"), new RuleSection(LATER, "Later")], [], [], [new CustomFieldSummary(NOTE, "Note", CustomFieldKind.Text, [])], [new TagSummary(81, "Urgent", default)])
    {
        IsOfPerson = true,
        FieldProjects = new Dictionary<long, string> { [NOTE] = "Launch" },
    };

    private static readonly RuleView REVIEWS = new(7, "Reviews today", IsOn: true, new RuleTrigger(RuleTriggerKind.NewlyMine, RuleTriggerChoice.Asked, null, null),
        [RuleEffect.Of(RuleActionKind.MoveToMySection) with { SectionId = TODAY }]);

    private static readonly RuleView BACK = new(8, "Back on top", IsOn: false, new RuleTrigger(RuleTriggerKind.BackToMe, RuleTriggerChoice.Any, null, null), [RuleEffect.Of(RuleActionKind.MoveToRecent)]);

    private static readonly ProjectRules RULES = new(RuleHolder.OfPerson(ME.Id), ME.Name, CanChange: true, IsPaused: false, CHOICES, [REVIEWS, BACK]);

    private IStringLocalizer<Strings> Words => Services.GetRequiredService<IStringLocalizer<Strings>>();

    public MyTasksRuleScreenTests() => Answer(RULES);

    [Theory]
    [InlineData("en", "Rules")]
    [InlineData("ar", "القواعد")]
    public void Rules_opens_from_the_menu_of_My_Tasks(string code, string rules)
    {
        UseLanguage(code);
        IRenderedComponent<MyTasksPage> page = RenderSignedIn<MyTasksPage>(ME);

        page.Find("#my-tasks-actions-button").Click();

        Assert.Equal((rules, "/my-tasks/rules"), (page.Find("#my-tasks-rules").TextContent.Trim(), page.Find("#my-tasks-rules").GetAttribute("href")));
    }

    [Theory]
    [InlineData("en", "Only you see these rules.", "A review is newly yours", "Move the task to “Today”", "A task comes back to you", "Move the task to Recently assigned")]
    [InlineData("ar", "لا يرى هذه القواعد أحد غيرك.", "تصل إليك مراجعة جديدة", "انقل المهمة إلى القسم «Today»", "تعود إليك مهمة", "انقل المهمة إلى المسندة حديثًا")]
    public void The_list_tells_each_rule_of_the_person_and_where_it_moves_tasks(string code, string order, params string[] told)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectRulesPage> page = ShowRules();

        Assert.StartsWith(order, page.Find("#rules-order").TextContent, StringComparison.Ordinal);
        Assert.Equal(told, page.FindAll(".rule-starts > p, .rule-does p").Select(line => line.TextContent));
        Assert.Equal("/my-tasks", page.Find(".breadcrumbs a").GetAttribute("href"));
        Assert.Equal(("/my-tasks/rules/7", "/my-tasks/rules/new"), (page.Find("#rule-7").GetAttribute("href"), page.Find("#new-rule").GetAttribute("href")));
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Each_list_of_a_rule_holds_its_one_action_or_branches(string code)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = RenderSignedIn<RulePage>(ME, parameters => parameters.Add(rule => rule.RuleId, REVIEWS.Id));
        Assert.Empty(page.FindAll("#add-rule-action"));

        page.Find("#add-rule-branches").Click();

        Assert.Empty(page.FindAll("#add-rule-action, #add-rule-branches, #add-rule-action-1"));
        Assert.Single(page.FindAll("#rule-branch-inside-1 #rule-action-0"));
        Assert.Single(page.FindAll("#add-rule-branches-1"));
        page.Find("#add-rule-action-2").Click();
        Assert.Empty(page.FindAll("#add-rule-action-2"));
        page.Find("#rule-action-menu-0-button").Click();
        page.Find("#rule-action-remove-0").Click();
        Assert.Single(page.FindAll("#add-rule-action-1"));
    }

    [Theory]
    [InlineData("en", "No rules yet.", "Reviews go to one section", "Move the task to “Later”")]
    [InlineData("ar", "لا قواعد بعد.", "المراجعات تذهب إلى قسم واحد", "انقل المهمة إلى القسم «Later»")]
    public void A_person_without_rules_is_offered_examples_of_their_own(string code, string none, string example, string moves)
    {
        UseLanguage(code);
        Answer(RULES with { Rules = [] });
        IRenderedComponent<ProjectRulesPage> page = ShowRules();
        Assert.Equal(none, page.Find("#no-rules").TextContent.Trim());
        Assert.Equal(["rule-example-NewReview", "rule-example-DueToday", "rule-example-NoDate"], page.FindAll("#rule-examples a").Select(link => link.Id));
        Assert.Contains(example, page.Find("#rule-example-NewReview").TextContent);
        AssertFitsAPhone(page);

        Navigation.NavigateTo(page.Find("#rule-example-NoDate").GetAttribute("href")!);
        IRenderedComponent<RulePage> rule = ShowRule(null);
        Assert.Contains(moves, rule.Find("#rule-action-0").TextContent);
        rule.Find("#rule-builder").Submit();

        RuleForm sent = Saved();
        Assert.Equal((ME.Id, LATER), (sent.Holder.PersonId, Assert.Single(sent.Actions).SectionId));
        Assert.Equal(FilterField.DueDate, Assert.Single(sent.Conditions!.Conditions).Field);
        Assert.EndsWith("/my-tasks/rules", Navigation.Uri, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_one_action_is_a_choice_of_the_persons_sections_and_Recently_assigned(string code)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = ShowRule(null);
        Assert.Empty(page.FindAll("#add-rule-action, #rule-action-menu-0-button"));
        page.Find("#rule-trigger").Click();
        page.Find("#rule-choice-RuleTriggerKindNewlyMineAny").Click();

        page.Find("#rule-action-0").Click();
        Assert.Equal([Words["RecentlyAssigned"], "Today", "Later"], page.FindAll(".rule-choice").Select(choice => choice.TextContent.Trim()));
        page.Find("#rule-choice-recent").Click();
        Assert.Contains(Words["RuleActionKindMoveToRecent"], page.Find("#rule-action-0").TextContent);
        page.Find($"#rule-choice-my-section-{TODAY}").Click();
        Assert.Equal([$"rule-choice-my-section-{TODAY}"], page.FindAll(".rule-choices [aria-pressed=true]").Select(choice => choice.Id));
        AssertFitsAPhone(page);
        page.Find("#rule-builder").Submit();

        RuleActionForm action = Assert.Single(Saved().Actions);
        Assert.Equal((RuleActionKind.MoveToMySection, TODAY), (action.Kind, action.SectionId));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Without_sections_of_their_own_a_person_can_still_pick_Recently_assigned(string code)
    {
        UseLanguage(code);
        Answer(RULES with { Choices = CHOICES with { Sections = [] } });
        IRenderedComponent<RulePage> page = ShowRule(null);

        page.Find("#rule-action-0").Click();

        Assert.Equal(["rule-choice-recent"], page.FindAll(".rule-choice").Select(choice => choice.Id));
        Assert.Contains(Words["RuleNoMySections"], page.Find("#rule-pane").TextContent);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Every_trigger_of_My_Tasks_is_offered_with_words_and_no_other(string code)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = ShowRule(null);
        page.Find("#rule-trigger").Click();

        string[] offered = [.. page.FindAll(".rule-choice").Select(choice => choice.Id!["rule-choice-".Length..])];
        Assert.Equal(
        [
            "RuleTriggerKindNewlyMineAny", "RuleTriggerKindNewlyMineAssigned", "RuleTriggerKindNewlyMineAsked", "RuleTriggerKindBackToMeAny", "RuleTriggerKindStatusSetAny", "RuleTriggerKindStatusSetChosen",
            "RuleTriggerKindStatusSetAnyCompleted", "RuleTriggerKindFieldChangedAny", "RuleTriggerKindTagAddedAny", "RuleTriggerKindTagAddedChosen", "RuleTriggerKindTagRemovedAny", "RuleTriggerKindTagRemovedChosen",
            "RuleTriggerKindDateChangedAny", "RuleTriggerKindDateComingAny",
        ], offered);
        Assert.All(offered, key => Assert.False(Words[key].ResourceNotFound, key));
        Assert.All([RuleTriggerKind.NewlyMine, RuleTriggerKind.BackToMe], kind => Assert.False(Words[$"RuleTriggerKind{kind}Cause"].ResourceNotFound));

        page.Find("#rule-choice-RuleTriggerKindDateComingAny").Click();
        Assert.Equal([Words["RuleDateDue"], Words["RuleDateReviewDue"]], DatesOffered(page));
        page.Find("#rule-choice-RuleTriggerKindDateChangedAny").Click();
        Assert.Equal([Words["RuleDateDue"], Words["RuleDateStart"], Words["RuleDateRequested"]], DatesOffered(page));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "A task's review due date comes", "Subtasks assigned to you", "Such as a project’s rule that gives you a task.")]
    [InlineData("ar", "يحل موعد المراجعة لمهمة", "المهام الفرعية المسندة إليك", "مثل قاعدة مشروع تُسند إليك مهمة.")]
    public void A_Review_due_date_is_told_and_the_switches_say_what_is_left_alone(string code, string when, string subtasks, string chained)
    {
        UseLanguage(code);
        RuleTrigger due = new(RuleTriggerKind.DateComing, RuleTriggerChoice.Any, null, null) { Date = RuleDate.ReviewDue, Day = RuleDay.ON_THE_DATE };
        Answer(RULES with { Rules = [REVIEWS with { Trigger = due }] });
        IRenderedComponent<RulePage> page = ShowRule(REVIEWS.Id);

        string[] hints = [.. page.FindAll(".rule-reach .field-hint").Select(hint => hint.TextContent)];

        Assert.Contains(when, page.Find("#rule-trigger").TextContent);
        Assert.StartsWith(subtasks, hints[0], StringComparison.Ordinal);
        Assert.StartsWith(chained, hints[1], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "The section Today (removed)")]
    [InlineData("ar", "القسم Today (لم يعد موجودًا)")]
    public void A_rule_whose_section_was_removed_says_so_until_another_is_picked(string code, string missing)
    {
        UseLanguage(code);
        RuleFault gone = RuleFault.Of(RulePart.Of(RuleStepKind.Action, 1).About(RuleThing.MyTaskSection, TODAY), (RuleFaultReason.Removed, "Today"));
        Answer(RULES with { Choices = CHOICES with { Sections = [new RuleSection(LATER, "Later")] }, Rules = [REVIEWS with { Faults = [gone] }] });
        IRenderedComponent<RulePage> page = ShowRule(REVIEWS.Id);
        Assert.EndsWith(missing, Plain(page.Find("#rule-faults li").TextContent), StringComparison.Ordinal);
        Assert.Contains("Today", page.Find("#rule-action-0 .rule-fault").TextContent);

        page.Find("#rule-action-0").Click();
        Assert.Equal(missing, Plain(page.Find("#rule-my-section-gone").TextContent));
        Assert.Empty(page.FindAll(".rule-choices [aria-pressed=true]"));
        page.Find($"#rule-choice-my-section-{LATER}").Click();
        Assert.Empty(page.FindAll("#rule-my-section-gone"));
        page.Find("#rule-builder").Submit();

        Assert.Equal(LATER, Assert.Single(Saved().Actions).SectionId);
    }

    [Theory]
    [InlineData("en", "Rules that need fixing: Reviews today, Due today")]
    [InlineData("ar", "قواعد تحتاج إلى إصلاح: Reviews today، Due today")]
    public void The_Undo_message_names_the_rules_a_removed_section_leaves_to_fix_and_Undo_puts_it_back(string code, string toFix)
    {
        UseLanguage(code);
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), new MyTasks([MyTaskLists.Group(), MyTaskLists.Group() with { SectionId = TODAY, Name = "Today" }]));
        Server.Answer<IMyWorkService, IReadOnlyList<string>>(service => service.RemoveSectionAsync(default, default), ["Reviews today", "Due today"]);
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<MyTasksPage> page = RenderSignedIn<MyTasksPage>(ME);
        page.Find($"#my-section-actions-{TODAY}-button").Click();

        page.Find($"#my-section-remove-{TODAY}").Click();

        message.WaitForAssertion(() => Assert.Equal(toFix, Plain(message.Find("#undo-rules-to-fix").TextContent)));
        AssertFitsAPhone(message);
        message.Find("#undo-button").Click();
        Assert.Single(Server.Sent<IMyWorkService, long>(service => service.RestoreSectionAsync(default, default)));
    }

    [Fact]
    public void A_rule_of_ones_own_that_uses_a_thing_is_listed_as_in_My_Tasks()
    {
        UseLanguage("en");

        IRenderedComponent<RuleUseList> list = Render<RuleUseList>(parameters => parameters.Add(uses => uses.Id, "uses").Add(uses => uses.Uses, new RulesAndFormsInUse([new RuleInUse(7, "Reviews today", "Huda", HasToStop: true) { IsMine = true }], 0, 0)));

        Assert.Contains("My tasks", list.Find("#uses-7").TextContent);
        Assert.DoesNotContain("Huda", list.Markup, StringComparison.Ordinal);
    }

    private static string Plain(string text) => text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty).Trim();

    private static string[] DatesOffered(IRenderedComponent<RulePage> page) => [.. page.FindAll("#rule-trigger-date option").Select(option => option.TextContent.Trim())];

    private void Answer(ProjectRules rules)
    {
        Server.Answer<IRuleService, ProjectRules>(service => service.GetMyRulesAsync(default), rules);
        Server.Answer<IRuleService, RuleChoices>(service => service.GetMyRuleChoicesAsync(null, default), rules.Choices);
    }

    private IRenderedComponent<ProjectRulesPage> ShowRules() => RenderSignedIn<ProjectRulesPage>(ME);

    private IRenderedComponent<RulePage> ShowRule(long? ruleId) => RenderSignedIn<RulePage>(ME, parameters => parameters.Add(page => page.RuleId, ruleId));
}
