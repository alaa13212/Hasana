using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Tests;

/// <summary>The Rules page of a team's Intake and the page a Rule of it is made on.</summary>
public sealed class IntakeRuleScreenTests : RuleScreenContextBase
{
    private const long ART = 1;
    private const long STUDIO = 2;
    private const long DINA = 41;
    private const long NOTE = 61;

    private static readonly RuleChoices CHOICES = new([], [new PersonSummary(DINA, "Dina Saleh", string.Empty), new PersonSummary(42, "Omar Haddad", string.Empty)],
        [new FilterChoice(ART, "Art"), new FilterChoice(STUDIO, "Studio")], [new CustomFieldSummary(NOTE, "Note", CustomFieldKind.Text, [])], [new TagSummary(81, "Urgent", default)])
    {
        IsOfIntake = true,
        Projects = [new RuleProject(DefaultServerAnswers.LAUNCH, "Launch", [])],
        Assignees = [new RuleAssignee(DINA, "Art", IsDirect: true)],
        FieldProjects = new Dictionary<long, string> { [NOTE] = "Launch" },
        Comments = [new RuleCommentExcerpt("Which size?", "Which size?")],
    };

    private static readonly RuleView ASKS = new(5, "Ask first", IsOn: true, new RuleTrigger(RuleTriggerKind.LandedInIntake, RuleTriggerChoice.ByForm, null, null),
    [
        RuleEffect.Of(RuleActionKind.AskRequester) with { Comment = "Which size?" },
        RuleEffect.Of(RuleActionKind.Forward) with { TeamId = STUDIO },
    ])
    { Conditions = new FilterGroup { Conditions = [HiddenField()] } };

    private static readonly ProjectRules RULES = new(RuleHolder.OfIntake(ART), "Art", CanChange: true, IsPaused: false, CHOICES, [ASKS]);

    public IntakeRuleScreenTests() => Answer(RULES);

    [Theory]
    [InlineData("en", "Rules")]
    [InlineData("ar", "القواعد")]
    public void Rules_opens_from_the_menu_of_the_Intake(string code, string rules)
    {
        UseLanguage(code);
        IRenderedComponent<IntakePage> page = Render<IntakePage>(parameters => parameters.Add(intake => intake.TeamId, ART));

        page.Find("#intake-actions-button").Click();

        Assert.Equal((rules, "/teams/1/intake/rules"), (page.Find("#intake-rules").TextContent.Trim(), page.Find("#intake-rules").GetAttribute("href")));
    }

    [Theory]
    [InlineData("en", "A task lands by a form", "something private", "Ask the Requester “Which size?”", "Forward the task to the team “Studio”")]
    [InlineData("ar", "تصل مهمة عبر نموذج", "شيء خاص", "اسأل طالب المهمة «Which size?»", "حوّل المهمة إلى الفريق «Studio»")]
    public void The_list_tells_each_rule_and_what_the_reader_may_not_know_as_private(string code, string when, string hidden, string asks, string forwards)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectRulesPage> page = ShowRules();

        Assert.Equal(when, page.Find(".rule-starts > p").TextContent);
        Assert.Contains(hidden, page.Find(".rule-only-if").TextContent);
        Assert.Equal([asks, forwards], page.FindAll(".rule-does p").Select(line => line.TextContent));
        Assert.Equal(["/teams/1", "/teams/1/intake"], page.FindAll(".breadcrumbs a").Select(link => link.GetAttribute("href")).Take(2));
        Assert.Equal(("/teams/1/intake/rules/5", "/teams/1/intake/rules/new"), (page.Find("#rule-5").GetAttribute("href"), page.Find("#new-rule").GetAttribute("href")));
        AssertFitsAPhone(page);

        Answer(RULES with { CanChange = false });
        page = ShowRules();
        Assert.Empty(page.FindAll("#new-rule, .dropdown, .toggle, .drag-handle"));
        Assert.Empty(ShowRule(ASKS.Id).FindAll("form, input, #rule-steps button"));
    }

    [Theory]
    [InlineData("en", "No rules yet.", "No date yet? Ask for one", "Ask the Requester a question", "When do you need this?")]
    [InlineData("ar", "لا قواعد بعد.", "لا تاريخ بعد؟ اسأل عنه", "اسأل طالب المهمة سؤالًا", "متى تحتاج إلى هذا؟")]
    public void An_Intake_without_rules_offers_its_own_examples(string code, string none, string example, string asks, string question)
    {
        UseLanguage(code);
        Answer(RULES with { Rules = [] });
        IRenderedComponent<ProjectRulesPage> page = ShowRules();
        Assert.Equal(none, page.Find("#no-rules").TextContent.Trim());
        Assert.Equal(["rule-example-FormWork", "rule-example-AskForDate", "rule-example-LongWait"], page.FindAll("#rule-examples a").Select(link => link.Id));
        Assert.Contains(example, page.Find("#rule-example-AskForDate").TextContent);
        AssertFitsAPhone(page);

        Navigation.NavigateTo(page.Find("#rule-example-AskForDate").GetAttribute("href")!);
        IRenderedComponent<RulePage> rule = ShowRule(null);
        Assert.EndsWith(asks, rule.Find("#rule-action-0 .rule-step-order + span").TextContent.Trim());
        rule.Find("#rule-builder").Submit();

        RuleForm sent = Saved();
        Assert.Equal((ART, question), (sent.Holder.TeamId, Assert.Single(sent.Actions).Comment));
        Assert.Equal(FilterField.RequestedDate, Assert.Single(sent.Conditions!.Conditions).Field);
    }

    [Theory]
    [InlineData("en", "Studio (retired)")]
    [InlineData("ar", "Studio (موقوف)")]
    public void A_retired_team_is_named_where_a_rule_picked_it_and_not_offered(string code, string named)
    {
        UseLanguage(code);
        Answer(RULES with { Choices = CHOICES with { Teams = [new FilterChoice(ART, "Art"), new FilterChoice(STUDIO, "Studio") { IsRetired = true }, new FilterChoice(3, "Film")] } });
        IRenderedComponent<RulePage> page = ShowRule(ASKS.Id);
        page.Find("#rule-action-1").Click();

        Assert.Contains(named, page.Find("#rule-action-team").TextContent.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty));
        page.Find("#rule-action-team").Click();
        Assert.Equal(["Film"], page.FindAll("#rule-action-team-options .picker-option").Select(option => option.TextContent.Trim()));
    }

    [Theory]
    [InlineData("en", "Assign the task to Dina Saleh", "Its Due date starts as the Requested date.", "waits in \u2068Studio\u2069’s Intake")]
    [InlineData("ar", "أسنِد المهمة إلى Dina Saleh", "يبدأ تاريخ استحقاقها بالتاريخ المطلوب", "تنتظر في طلبات فريق")]
    public void A_member_or_another_team_is_picked_and_the_step_says_what_will_come_of_it(string code, string assigned, string due, string waits)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = OpenAction("RuleActionAssignMember");
        Assert.Empty(page.FindAll("#rule-action-to"));
        page.Find("#rule-action-person").Click();
        Assert.Equal(["Dina Saleh"], page.FindAll("#rule-action-person-options .picker-option").Select(option => option.TextContent.Trim()));
        page.Find("#rule-action-person-options .picker-option").Click();
        Assert.Contains(assigned, page.Find("#rule-action-0").TextContent);
        Assert.Contains(due, page.Find("#rule-action-0-hint").TextContent);

        page.Find("#rule-choice-RuleActionKindForward").Click();
        page.Find("#rule-action-team").Click();
        Assert.Equal(["Studio"], page.FindAll("#rule-action-team-options .picker-option").Select(option => option.TextContent.Trim()));
        page.Find("#rule-action-team-options .picker-option").Click();
        Assert.Contains(waits.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty), page.Find("#rule-action-0-hint").TextContent);
        page.Find("#rule-builder").Submit();

        Assert.Equal((RuleActionKind.Forward, STUDIO), (Saved().Actions[0].Kind, Saved().Actions[0].TeamId));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Every_step_of_an_Intake_is_offered_with_words_and_no_other(string code)
    {
        UseLanguage(code);
        IStringLocalizer<Strings> words = Services.GetRequiredService<IStringLocalizer<Strings>>();
        IRenderedComponent<RulePage> page = OpenAction("RuleActionAssignMember");
        Assert.Equal(RuleHolder.INTAKE_ACTIONS.Select(kind => $"rule-choice-{RuleActionText.KeyOf(kind, isOfIntake: true)}").Order(), page.FindAll(".rule-choice").Select(choice => choice.Id!).Order());
        foreach (RuleActionKind kind in RuleHolder.INTAKE_ACTIONS)
        {
            string key = RuleActionText.KeyOf(kind, isOfIntake: true);
            Assert.False(words[key].ResourceNotFound, key);
            page.Find($"#rule-choice-{key}").Click();
            Assert.Single(page.FindAll("#rule-choice-details"));
        }

        page.Find("#rule-trigger").Click();
        string[] offered = [.. page.FindAll(".rule-choice").Select(choice => choice.Id!["rule-choice-".Length..])];
        Assert.Equal(13, offered.Length);
        Assert.All(offered, key => Assert.False(words[key].ResourceNotFound, key));
        Assert.All(RuleHolder.LANDINGS.Skip(1), landing => Assert.Contains($"RuleTriggerKindLandedInIntake{landing}", offered));

        page.Find("#rule-choice-RuleTriggerRequestedDateMoves").Click();
        Assert.Empty(page.FindAll("#rule-trigger-date"));
        page.Find("#rule-choice-RuleTriggerKindFieldChangedAny").Click();
        page.Find("#rule-trigger-field").Click();
        Assert.Equal("Note (Launch)", Plain(page.Find("#rule-trigger-field-options .picker-option").TextContent));

        Assert.All([Refusal.RuleStepNotAllowed], reason => Assert.False(words[$"Refusal{reason}"].ResourceNotFound));
        Assert.All([Refusal.NoRequester, Refusal.AlreadyInThatIntake, Refusal.NotInIntake], reason => Assert.False(words[$"RuleSkipped{reason}"].ResourceNotFound));
        Assert.All([RuleTriggerKind.TriageTargetPassed, RuleTriggerKind.LandedInIntake], kind => Assert.False(words[$"RuleTriggerKind{kind}Cause"].ResourceNotFound));
    }

    [Theory]
    [InlineData("en", "Subtasks that land in this Intake.", "Such as a project’s rule that sends a task here.")]
    [InlineData("ar", "المهام الفرعية التي تصل إلى طلبات هذا الفريق.", "مثل قاعدة مشروع ترسل مهمة إلى هنا.")]
    public void The_switches_say_what_is_left_alone_in_an_Intake(string code, string subtasks, string chained)
    {
        UseLanguage(code);

        string[] hints = [.. ShowRule(ASKS.Id).FindAll(".rule-reach .field-hint").Select(hint => hint.TextContent)];

        Assert.StartsWith(subtasks, hints[0], StringComparison.Ordinal);
        Assert.StartsWith(chained, hints[1], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Rules of the Intake", "None", "On", "its steps were changed")]
    [InlineData("ar", "قواعد طلبات الفريق", "لا شيء", "مفعّلة", "تغيّرت خطواتها")]
    public void The_teams_change_list_tells_a_change_of_a_rule(string code, string title, string none, string on, string edited)
    {
        UseLanguage(code);

        IRenderedComponent<TeamPolicyChangeList> list = Render<TeamPolicyChangeList>(parameters => parameters.Add(component => component.Changes,
            [new PolicyChange { Policy = TeamPolicy.IntakeRules, To = new IntakeRuleRecord("Ask first", IsOn: true, IsEdited: true).ToValues(), ChangedBy = "Dina Saleh" }]));

        Assert.All([title, none, "Ask first", on, edited], words => Assert.Contains(words, list.Markup, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("en", true, "Codename (removed)", "The field Codename (removed)")]
    [InlineData("en", false, "something that was removed", "The field something that was removed")]
    [InlineData("ar", true, "Codename (لم يعد موجودًا)", "الحقل Codename (لم يعد موجودًا)")]
    [InlineData("ar", false, "شيء أُزيل", "الحقل شيء أُزيل")]
    public void A_field_that_is_renamed_or_gone_is_told_by_its_old_name_only_to_who_may_know_it(string code, bool isKnown, string told, string fault)
    {
        UseLanguage(code);
        FilterCondition condition = isKnown ? new FilterCondition { Field = FilterField.CustomField, CustomName = "Codename", CustomKind = CustomFieldKind.Text, Operator = FilterOperator.Contains, Values = ["Nadir"] } : HiddenField();
        condition.IsUnavailable = true;
        RuleFault gone = RuleFault.Of(RulePart.Of(RuleStepKind.Conditions).About(RuleThing.Field, 0), (RuleFaultReason.Removed, isKnown ? "Codename" : null));
        Answer(RULES with { Rules = [ASKS with { Conditions = new FilterGroup { Conditions = [condition] }, Faults = [gone] }] });

        Assert.Equal(told, Plain(ShowRules().Find(".rule-only-if .rule-fault").TextContent));
        IRenderedComponent<RulePage> page = ShowRule(ASKS.Id);
        Assert.Equal(told, Plain(page.Find("#rule-conditions .rule-fault").TextContent));
        Assert.EndsWith(fault, Plain(page.Find("#rule-faults li").TextContent), StringComparison.Ordinal);
        Assert.Equal(isKnown, page.Markup.Contains("Codename", StringComparison.Ordinal));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "A task without a due date is skipped.")]
    [InlineData("ar", "تُتخطّى المهمة التي ليس لها تاريخ استحقاق.")]
    public void Setting_the_Start_date_in_an_Intake_tells_only_that_it_needs_a_Due_date(string code, string skipped)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = OpenAction("RuleActionKindSetDate");
        Assert.Empty(page.FindAll("#rule-action-0-hint"));

        page.Find("#rule-action-date").Change("1");

        Assert.Equal(skipped, page.Find("#rule-action-0-hint").TextContent);
        AssertFitsAPhone(page);
    }

    private static FilterCondition HiddenField()
    {
        FilterCondition condition = new() { Field = FilterField.CustomField, CustomName = "Codename", CustomKind = CustomFieldKind.Text, Values = ["Nadir"] };
        condition.Hide();
        return condition;
    }

    private static string Plain(string text) => text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty).Trim();

    private void Answer(ProjectRules rules)
    {
        Server.Answer<IRuleService, ProjectRules>(service => service.GetIntakeRulesAsync(0, default), rules);
        Server.Answer<IRuleService, RuleChoices>(service => service.GetIntakeRuleChoicesAsync(0, null, default), rules.Choices);
    }

    private IRenderedComponent<ProjectRulesPage> ShowRules() => Render<ProjectRulesPage>(parameters => parameters.Add(page => page.TeamId, ART));

    private IRenderedComponent<RulePage> ShowRule(long? ruleId) => Render<RulePage>(parameters => parameters.Add(page => page.TeamId, ART).Add(page => page.RuleId, ruleId));

    /// <summary>Opens a new Rule, started by a task that lands in any way, at the choices of the action offered by <paramref name="key" />.</summary>
    private IRenderedComponent<RulePage> OpenAction(string key)
    {
        IRenderedComponent<RulePage> page = ShowRule(null);
        page.Find("#rule-trigger").Click();
        page.Find("#rule-choice-RuleTriggerLandedHere").Click();
        page.Find("#rule-action-0").Click();
        page.Find($"#rule-choice-{key}").Click();
        return page;
    }
}
