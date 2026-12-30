using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.RemoteService;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>How a Rule that names something gone is shown, and what is said before something a Rule uses is removed.</summary>
public sealed class RuleFixingScreenTests : LocalisedContextBase
{
    private const long DOING = 31;
    private const long OMAR = 43;
    private const long TAG = 81;

    private static readonly RuleFault MOVES_NOWHERE = RuleFault.Of(RulePart.Of(RuleStepKind.Action, 1).About(RuleThing.Section, DOING), (RuleFaultReason.Removed, "Doing"));
    private static readonly RuleFault WAITS_FOR_NOBODY = RuleFault.Of(RulePart.Of(RuleStepKind.Trigger).About(RuleThing.Person, OMAR), (RuleFaultReason.Deactivated, "Omar Haddad"));
    private static readonly RuleFault HIDDEN = RuleFault.Of(RulePart.Of(RuleStepKind.Conditions).About(RuleThing.Section, DOING), (RuleFaultReason.Removed, null));

    private readonly StubBrowserElements _elements = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));

    public RuleFixingScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<TimeProvider>(_clock);
    }

    [Theory]
    [InlineData("en", "Needs fixing", "Needs fixing: stopped", "Doing (removed)", "Omar Haddad (deactivated)")]
    [InlineData("ar", "تحتاج إلى إصلاح", "تحتاج إلى إصلاح: متوقفة", "Doing (لم يعد موجودًا)", "Omar Haddad (حساب معطَّل)")]
    public void The_list_marks_a_broken_rule_and_names_what_is_missing_in_red(string code, string skips, string stopped, string section, string person)
    {
        UseLanguage(code);
        Answer(canChange: true, RuleOf(1, MOVES_NOWHERE), RuleOf(2, WAITS_FOR_NOBODY), RuleOf(3));

        IRenderedComponent<ProjectRulesPage> page = Render<ProjectRulesPage>(parameters => parameters.Add(rules => rules.ProjectId, DefaultServerAnswers.LAUNCH));

        Assert.Equal((skips, stopped), (page.Find("#rule-fixing-1").TextContent, page.Find("#rule-fixing-2").TextContent));
        Assert.Empty(page.FindAll("#rule-fixing-3"));
        Assert.Equal([section, person], page.FindAll(".rule-fault").Select(fault => fault.TextContent));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", true, "Needs fixing: this rule skips an action", "Then: The section Doing (removed)")]
    [InlineData("en", false, "Needs fixing: this rule skips an action", "Then: The section Doing (removed)")]
    [InlineData("ar", true, "تحتاج إلى إصلاح: تتخطى هذه القاعدة إجراءً", "Doing (لم يعد موجودًا)")]
    [InlineData("ar", false, "تحتاج إلى إصلاح: تتخطى هذه القاعدة إجراءً", "Doing (لم يعد موجودًا)")]
    public void The_box_on_the_rule_s_page_says_what_is_missing_to_everyone_who_reads_it(string code, bool canChange, string heading, string missing)
    {
        UseLanguage(code);
        Answer(canChange, RuleOf(1, MOVES_NOWHERE));

        IRenderedComponent<RulePage> page = Open(1);

        Assert.Equal(heading, page.Find("#rule-fixing p").TextContent);
        Assert.Contains(missing, Assert.Single(page.FindAll("#rule-faults li")).TextContent, StringComparison.Ordinal);
        Assert.NotNull(page.Find("#rule-faults .rule-fault"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_box_has_words_for_every_kind_of_thing_that_can_go(string code)
    {
        UseLanguage(code);
        RuleThing[] things = Enum.GetValues<RuleThing>();
        Answer(canChange: true, RuleOf(1, things.Select(thing => RuleFault.Of(RulePart.Of(RuleStepKind.Conditions).About(thing, DOING), (RuleFaultReason.Removed, "Launch"))).ToArray()));

        IRenderedComponent<RulePage> page = Open(1);

        Assert.Equal(things.Length, page.FindAll("#rule-faults .rule-fault").Count);
        Assert.All(page.FindAll("#rule-faults li"), fault => Assert.DoesNotContain("RuleMissing", fault.TextContent, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("en", "Crew (a team fills it, and a team cannot follow)")]
    [InlineData("ar", "Crew (يشغله فريق، والفريق لا يمكنه المتابعة)")]
    public void A_role_that_a_team_fills_is_not_called_unfilled(string code, string missing)
    {
        UseLanguage(code);
        Answer(canChange: true, RuleOf(1, RuleFault.Of(RulePart.Of(RuleStepKind.Action, 1).About(RuleThing.Role, 51), (RuleFaultReason.TeamCannotFollow, "Crew"))));

        Assert.Contains(missing, Assert.Single(Open(1).FindAll("#rule-faults li")).TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", RuleFaultReason.NotFilled, "Crew (nobody fills it)", "Assignee: whoever fills “Crew (nobody fills it)”")]
    [InlineData("en", RuleFaultReason.FilledByTeam, "Crew (a team fills it, and this takes a person)", "Assignee: whoever fills")]
    [InlineData("en", RuleFaultReason.FilledByPerson, "Crew (a person fills it, and this takes a team)", "Assignee: whoever fills")]
    [InlineData("ar", RuleFaultReason.NotFilled, "Crew (لا أحد يشغله)", "من يشغل دور")]
    [InlineData("ar", RuleFaultReason.FilledByTeam, "Crew (يشغله فريق، والمطلوب هنا شخص)", "من يشغل دور")]
    [InlineData("ar", RuleFaultReason.FilledByPerson, "Crew (يشغله شخص، والمطلوب هنا فريق)", "من يشغل دور")]
    public void A_condition_whose_role_nobody_stands_in_for_says_why_and_takes_somebody_in_its_place(string code, RuleFaultReason reason, string why, string condition)
    {
        UseLanguage(code);
        Server.Answer<ITaskFilterService, FilterChoices>(service => service.GetChoicesAsync(default, default), new FilterChoices([new PersonSummary(OMAR, "Omar Haddad", string.Empty)], [], [], [], [], [], []));
        Server.Answer<IRuleService, SavedRule>(service => service.SaveRuleAsync(default!, default), new SavedRule(3, 2));
        Answer(canChange: true, RuleNamingRole(reason));

        IRenderedComponent<ProjectRulesPage> list = Render<ProjectRulesPage>(parameters => parameters.Add(rules => rules.ProjectId, DefaultServerAnswers.LAUNCH));
        Assert.Contains(why, Plain(list.Find(".rule-only-if .rule-fault")), StringComparison.Ordinal);
        IRenderedComponent<RulePage> page = Open(3);
        Assert.Contains(why, Plain(page.Find("#rule-faults li")), StringComparison.Ordinal);
        Assert.Contains(condition, Plain(page.Find("#rule-conditions")), StringComparison.Ordinal);
        AssertFitsAPhone(page);

        page.Find("#rule-conditions").Click();
        page.Find("#rule-filter-0-values-button").Click();
        page.Find("#rule-filter-0-values-menu [role=option]").Click();
        page.Find("#rule-builder").Submit();

        RuleForm sent = Assert.Single(Server.Sent<IRuleService, RuleForm>(service => service.SaveRuleAsync(default!, default)));
        Assert.Equal([$"{OMAR}"], Assert.Single(sent.Conditions!.Conditions).Values);
    }

    [Theory]
    [InlineData("en", FilterOperator.IsEmpty)]
    [InlineData("en", FilterOperator.IsNotEmpty)]
    [InlineData("ar", FilterOperator.IsEmpty)]
    [InlineData("ar", FilterOperator.IsNotEmpty)]
    public void A_comparison_that_takes_no_values_lets_go_of_the_role_it_hides(string code, FilterOperator filterOperator)
    {
        UseLanguage(code);
        Server.Answer<IRuleService, SavedRule>(service => service.SaveRuleAsync(default!, default), new SavedRule(3, 2));
        RuleView rule = RuleNamingRole(RuleFaultReason.NotFilled);
        Answer(canChange: true, rule);
        IRenderedComponent<RulePage> page = Open(3);

        page.Find("#rule-conditions").Click();
        page.Find("#rule-filter-0-operator").Change($"{FilterFields.OperatorsOf(rule.Conditions!.Conditions[0]).ToList().IndexOf(filterOperator)}");
        Assert.Empty(page.FindAll("#rule-filter-0-values-button, #rule-filter-0-unavailable"));
        page.Find("#rule-builder").Submit();

        FilterCondition sent = Assert.Single(Assert.Single(Server.Sent<IRuleService, RuleForm>(service => service.SaveRuleAsync(default!, default))).Conditions!.Conditions);
        Assert.Equal((filterOperator, 0), (sent.Operator, sent.Values.Count));
    }

    [Theory]
    [InlineData("en", "Needs fixing: this rule has stopped", "something that was removed")]
    [InlineData("ar", "تحتاج إلى إصلاح: توقفت هذه القاعدة", "شيء أُزيل")]
    public void A_stopped_rule_says_so_and_leaves_unnamed_what_the_reader_may_not_know(string code, string heading, string unnamed)
    {
        UseLanguage(code);
        Answer(canChange: true, RuleOf(1, HIDDEN, MOVES_NOWHERE));

        IRenderedComponent<RulePage> page = Open(1);

        Assert.Equal(heading, page.Find("#rule-fixing p").TextContent);
        IReadOnlyList<IElement> faults = page.FindAll("#rule-faults li");
        Assert.Equal(2, faults.Count);
        Assert.Contains(unnamed, faults[0].TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_rule_that_works_shows_no_box()
    {
        UseLanguage("en");
        Answer(canChange: true, RuleOf(3));

        Assert.Empty(Open(3).FindAll("#rule-fixing, .rule-fault"));
    }

    [Theory]
    [InlineData("en", "\u2068Urgent\u2069 is in use", "Goes on and skips an action", "Stops until it is fixed", "And 3 more rules.", "1 rule in a project you cannot read.")]
    [InlineData("ar", "\u2068Urgent\u2069 قيد الاستخدام", "تستمر وتتخطى إجراءً", "تتوقف إلى أن تُصلَح", "و3 قواعد أخرى.", "قاعدة واحدة في مشروع لا يمكنك الاطلاع عليه.")]
    public void Removing_what_rules_use_names_them_first_and_goes_on_once_confirmed(string code, string title, string skips, string stops, string more, string hidden)
    {
        UseLanguage(code);
        Uses(new RulesAndFormsInUse([new RuleInUse(4, "Tag it", "Launch", HasToStop: false), new RuleInUse(5, "Watch it", "Art", HasToStop: true) { IsOfIntake = true }], 3, 1));
        IRenderedComponent<ProjectTags> tags = ShowTags();

        tags.Find($"#unlist-tag-{TAG}").Click();

        Assert.Equal(["tag-rules"], _elements.OpenedDialogs);
        Assert.Empty(Removed());
        Assert.Equal(title, tags.Find("#tag-rules-title").TextContent);
        Assert.Contains(skips, tags.Find("#tag-rules-rules-4").TextContent, StringComparison.Ordinal);
        Assert.Contains(stops, tags.Find("#tag-rules-rules-5").TextContent, StringComparison.Ordinal);
        Assert.Contains(code == "ar" ? "طلبات فريق" : "Intake of", tags.Find("#tag-rules-rules-5").TextContent, StringComparison.Ordinal);
        Assert.Equal((more, hidden), (tags.Find("#tag-rules-rules-more").TextContent, tags.Find("#tag-rules-rules-hidden").TextContent));
        AssertFitsAPhone(tags);

        tags.Find("#tag-rules-confirm").Click();

        Assert.Equal(TAG, Assert.Single(Removed()).TagId);
        RuleUseQuery asked = Assert.Single(Server.Sent<IRuleUseService, RuleUseQuery>(service => service.FindRulesAndFormsUsingAsync(default!, default)));
        Assert.Equal((RuleThing.Tag, DefaultServerAnswers.LAUNCH, TAG), (asked.Thing, asked.ProjectId, Assert.Single(asked.Ids)));
    }

    [Theory]
    [InlineData("en", false, "Tasks from these forms will come without it:")]
    [InlineData("en", true, "Once this is done, these rules need fixing:")]
    [InlineData("ar", false, "المهام الواردة من هذه النماذج ستأتي من دونه:")]
    [InlineData("ar", true, "بعد هذا الإجراء ستحتاج هذه القواعد إلى إصلاح:")]
    public void Removing_what_forms_use_names_them_with_rules_or_without(string code, bool hasRules, string intro)
    {
        UseLanguage(code);
        Uses(new RulesAndFormsInUse(hasRules ? [new RuleInUse(4, "Tag it", "Launch", HasToStop: false)] : [], 0, 0) { Forms = [new FilterChoice(71, "Banner request"), new FilterChoice(72, "طلب لافتة")] });
        IRenderedComponent<ProjectTags> tags = ShowTags();

        tags.Find($"#unlist-tag-{TAG}").Click();

        Assert.Equal(["tag-rules"], _elements.OpenedDialogs);
        Assert.Empty(Removed());
        Assert.Contains(intro, tags.Find("#tag-rules").TextContent, StringComparison.Ordinal);
        Assert.Equal(["Banner request", "طلب لافتة"], tags.FindAll("#tag-rules-rules-forms li").Select(form => form.TextContent));
        Assert.Equal(hasRules, tags.FindAll("#tag-rules-rules-forms-intro").Count == 1);
        AssertFitsAPhone(tags);
        tags.Find("#tag-rules-confirm").Click();
        Assert.Single(Removed());
    }

    [Fact]
    public void Removing_what_no_rule_uses_or_what_cannot_be_asked_about_goes_on_at_once()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectTags> tags = ShowTags();

        tags.Find($"#unlist-tag-{TAG}").Click();
        Server.Refuse<IRuleUseService, RulesAndFormsInUse>(service => service.FindRulesAndFormsUsingAsync(default!, default), Refusal.UnknownProject);
        tags.Find($"#unlist-tag-{TAG}").Click();

        Assert.Equal(2, Removed().Count);
        Assert.Empty(_elements.OpenedDialogs);
    }

    [Theory]
    [InlineData("en", "Checking which rules use this…", "Once this is done, these rules need fixing:")]
    [InlineData("ar", "يجري البحث عن القواعد التي تستخدم هذا…", "بعد هذا الإجراء ستحتاج هذه القواعد إلى إصلاح:")]
    public void Confirming_a_deletion_names_the_rules_read_when_the_dialog_opens(string code, string checking, string intro)
    {
        UseLanguage(code);
        TaskCompletionSource<RulesAndFormsInUse> held = Server.Hold<IRuleUseService, RulesAndFormsInUse>(service => service.FindRulesAndFormsUsingAsync(default!, default));
        IRenderedComponent<ProjectSettingsPage> page = AskToDeleteProject();
        Assert.Equal(checking, page.Find("#delete-project-uses").TextContent.Trim());
        Assert.True(page.Find("#delete-project-confirm").HasAttribute("disabled"));
        held.SetResult(new RulesAndFormsInUse([new RuleInUse(4, "Hand over", "Print", HasToStop: false)], 0, 0));

        page.WaitForAssertion(() => Assert.Contains("Hand over", page.Find("#delete-project-uses-rules-4").TextContent, StringComparison.Ordinal));
        Assert.Equal(intro, page.Find("#delete-project-uses p").TextContent);
        Assert.False(page.Find("#delete-project-confirm").HasAttribute("disabled"));
        RuleUseQuery asked = Assert.Single(Server.Sent<IRuleUseService, RuleUseQuery>(service => service.FindRulesAndFormsUsingAsync(default!, default)));
        Assert.Equal((RuleThing.Project, DefaultServerAnswers.LAUNCH), (asked.Thing, Assert.Single(asked.Ids)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_lookup_that_fails_lets_the_removal_go_on(bool isOffline)
    {
        UseLanguage("en");
        Server.Fault<IRuleUseService, RulesAndFormsInUse>(service => service.FindRulesAndFormsUsingAsync(default!, default), isOffline ? new HttpRequestException("offline") : new RemoteServiceException("fault", 500));

        ShowTags().Find($"#unlist-tag-{TAG}").Click();
        IRenderedComponent<ProjectSettingsPage> page = AskToDeleteProject();

        Assert.Single(Removed());
        Assert.Empty(page.Find("#delete-project-uses").TextContent.Trim());
        Assert.False(page.Find("#delete-project-confirm").HasAttribute("disabled"));
    }

    [Fact]
    public async Task A_lookup_that_never_answers_is_given_up_and_the_removal_goes_on()
    {
        UseLanguage("en");
        Server.Hold<IRuleUseService, RulesAndFormsInUse>(service => service.FindRulesAndFormsUsingAsync(default!, default));
        IRenderedComponent<ProjectTags> tags = ShowTags();
        IRenderedComponent<ProjectSettingsPage> page = AskToDeleteProject();
        Task removing = tags.Find($"#unlist-tag-{TAG}").ClickAsync();
        Assert.Empty(Removed());
        Assert.True(page.Find("#delete-project-confirm").HasAttribute("disabled"));

        await page.InvokeAsync(() => _clock.Advance(IRuleUseLookup.READ_LIMIT));

        await removing.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken);
        page.WaitForAssertion(() => Assert.False(page.Find("#delete-project-confirm").HasAttribute("disabled")));
        Assert.Empty(page.Find("#delete-project-uses").TextContent.Trim());
        Assert.Single(Removed());
    }

    private static string Plain(IElement element) => Flat(element.TextContent.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty));

    /// <summary>A stopped Rule whose only condition names a Template role that nobody stands in for because of <paramref name="reason" />.</summary>
    private static RuleView RuleNamingRole(RuleFaultReason reason)
    {
        FilterCondition named = new() { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = [FilterValues.OfRole(51)], IsUnavailable = true };
        return RuleOf(3, RuleFault.Of(RulePart.Of(RuleStepKind.Conditions).About(RuleThing.Role, 51), (reason, "Crew"))) with { Conditions = new FilterGroup { Conditions = [named] } };
    }

    private static RuleView RuleOf(long id, params RuleFault[] faults) =>
        new(id, $"Rule {id}", IsOn: true, id == 2 ? new RuleTrigger(RuleTriggerKind.AssignedToPerson, RuleTriggerChoice.Chosen, null, null) { PersonId = OMAR } : new RuleTrigger(RuleTriggerKind.AddedToProject, RuleTriggerChoice.Any, null, null),
            [id == 1 ? new RuleEffect(RuleActionKind.MoveToSection, DOING, null) : new RuleEffect(RuleActionKind.SetStatus, null, WorkStatus.Done)])
        { Faults = faults };

    private void Answer(bool canChange, params RuleView[] rules)
    {
        RuleChoices choices = new([], [], [], [], []);
        Server.Answer<IRuleService, ProjectRules>(service => service.GetRulesAsync(0, default), new ProjectRules(RuleHolder.OfProject(DefaultServerAnswers.LAUNCH), "Launch", canChange, IsPaused: false, choices, rules));
        Server.Answer<IRuleService, RuleChoices>(service => service.GetRuleChoicesAsync(0, null, default), choices);
    }

    private IRenderedComponent<RulePage> Open(long ruleId) => Render<RulePage>(parameters => parameters.Add(rule => rule.ProjectId, DefaultServerAnswers.LAUNCH).Add(rule => rule.RuleId, ruleId));

    private void Uses(RulesAndFormsInUse uses) => Server.Answer<IRuleUseService, RulesAndFormsInUse>(service => service.FindRulesAndFormsUsingAsync(default!, default), uses);

    private IRenderedComponent<ProjectTags> ShowTags()
    {
        Server.Answer<ITagService, IReadOnlyList<ProjectTagView>>(service => service.GetProjectTagsAsync(0, default), [new ProjectTagView(TAG, "Urgent", default, [], false)]);
        return Render<ProjectTags>(parameters => parameters.Add(list => list.ProjectId, DefaultServerAnswers.LAUNCH).Add(list => list.Settings, DefaultServerAnswers.LAUNCH_SETTINGS));
    }

    /// <summary>Opens the settings of a project the person may delete, and the dialog that asks to confirm it, which only then looks for Rules.</summary>
    private IRenderedComponent<ProjectSettingsPage> AskToDeleteProject()
    {
        Server.Answer<IProjectService, ProjectSettings>(service => service.GetProjectSettingsAsync(0, default), DefaultServerAnswers.LAUNCH_SETTINGS with { CanDelete = true });
        int asked = Server.CallsTo<IRuleUseService>(service => service.FindRulesAndFormsUsingAsync(default!, default)).Count;
        IRenderedComponent<ProjectSettingsPage> page = Render<ProjectSettingsPage>(parameters => parameters.Add(shown => shown.ProjectId, DefaultServerAnswers.LAUNCH));
        Assert.Equal(asked, Server.CallsTo<IRuleUseService>(service => service.FindRulesAndFormsUsingAsync(default!, default)).Count);
        page.Find("#delete-project").Click();
        return page;
    }

    private IReadOnlyList<ProjectTagForm> Removed() => Server.Sent<ITagService, ProjectTagForm>(service => service.RemoveProjectTagAsync(default!, default));
}
