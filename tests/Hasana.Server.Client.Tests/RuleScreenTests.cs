using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>A project's Rules page and the page a Rule is made on.</summary>
public sealed class RuleScreenTests : LocalisedContextBase
{
    private const long CLOSES = 81;
    private const long STARTS = 82;
    private const long DOING = 31;
    private const long DONE = 32;

    private static readonly IReadOnlyList<RuleSection> SECTIONS = [new(DOING, "Doing"), new(DONE, "منجز")];

    private static readonly RuleView CLOSING = new(CLOSES, "Close finished work", IsOn: true, new RuleTrigger(RuleTriggerKind.MovedToSection, RuleTriggerChoice.Chosen, DONE, null),
    [
        new RuleEffect(RuleActionKind.SetStatus, null, WorkStatus.Done),
        new RuleEffect(RuleActionKind.MoveToSection, DOING, null),
    ]);

    private static readonly RuleView STARTING = new(STARTS, "Start", IsOn: false, new RuleTrigger(RuleTriggerKind.AddedToProject, RuleTriggerChoice.Any, null, null),
        [new RuleEffect(RuleActionKind.MoveToSection, 99, null)]);

    private static readonly ProjectRules RULES = new(RuleHolder.OfProject(DefaultServerAnswers.LAUNCH), "Launch", CanChange: true, IsPaused: false, RuleChoices.NONE with { Sections = SECTIONS }, [CLOSING, STARTING]);

    private readonly StubBrowserElements _elements = new();
    private readonly StubBrowserDragging _dragging = new();

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public RuleScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Answer(RULES);
        Server.Answer<IRuleService, SavedRule>(service => service.SaveRuleAsync(default!, default), new SavedRule(83, 1));
        Server.Answer<IRuleService>(service => service.SetOnAsync(default!, default));
        Server.Answer<IRuleService>(service => service.MoveRuleAsync(default!, default));
        Server.Answer<IRuleService>(service => service.DeleteRuleAsync(0, default));
    }

    [Theory]
    [InlineData("en", "Rules")]
    [InlineData("ar", "القواعد")]
    public void Rules_opens_from_the_projects_menu(string code, string rules)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));

        page.Find("#project-actions-button").Click();

        Assert.Equal((rules, "/projects/1/rules"), (page.Find("#project-rules").TextContent.Trim(), page.Find("#project-rules").GetAttribute("href")));
    }

    [Theory]
    [InlineData("en", "A task moves to “منجز”", "Set the task to Done", "Move the task to “Doing”", "A task is added to the project", "Move the task to a section that was removed")]
    [InlineData("ar", "تنتقل مهمة إلى القسم «منجز»", "غيّر حالة المهمة إلى «تم»", "انقل المهمة إلى القسم «Doing»", "تُضاف مهمة إلى المشروع", "انقل المهمة إلى قسم أُزيل")]
    public void The_list_tells_each_rule_in_whole_sentences_and_dims_one_that_is_off(string code, string when, string first, string second, string added, string removed)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectRulesPage> page = ShowRules();

        IElement[] rows = page.FindAll("#rules > li").ToArray();
        Assert.Equal([when, added], rows.Select(row => row.QuerySelector(".rule-starts > p")!.TextContent));
        Assert.Equal([first, second], rows[0].QuerySelectorAll(".rule-does p").Select(line => line.TextContent));
        Assert.Equal(removed, rows[1].QuerySelector(".rule-does")!.TextContent.Trim());
        Assert.Equal([false, true], rows.Select(row => row.ClassList.Contains("is-off")));
        Assert.Equal([true, false], page.FindAll("#rules .toggle").Select(toggle => toggle.HasAttribute("checked")));
        Assert.Equal($"/projects/1/rules/{CLOSES}", page.Find($"#rule-{CLOSES}").GetAttribute("href"));
        Assert.Equal("/projects/1/rules/new", page.Find("#new-rule").GetAttribute("href"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task The_switch_the_menu_the_handle_and_dragging_save_at_once(string code)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectRulesPage> page = ShowRules();

        page.Find($"#rule-switch-{STARTS}").Change(true);
        page.Find($"#rule-actions-{CLOSES}-button").Click();
        Assert.True(page.Find($"#rule-up-{CLOSES}").HasAttribute("disabled"));
        page.Find($"#rule-down-{CLOSES}").Click();
        page.Find($"#rule-handle-{CLOSES}").KeyDown("ArrowUp");
        page.Find($"#rule-handle-{STARTS}").KeyDown("ArrowUp");
        await _dragging.DropAsync(new ItemDrop(CLOSES, null, 2));

        RuleSwitchForm switched = Assert.Single(Server.Sent<IRuleService, RuleSwitchForm>(service => service.SetOnAsync(default!, default)));
        Assert.Equal((STARTS, true), (switched.RuleId, switched.IsOn));
        Assert.Equal([(CLOSES, 1), (STARTS, -1), (CLOSES, 1)], Server.Sent<IRuleService, MoveRuleForm>(service => service.MoveRuleAsync(default!, default)).Select(move => (move.RuleId, move.Places)));
        Assert.Equal([$"rule-handle-{STARTS}"], _elements.Focused);
    }

    [Fact]
    public void A_deleted_rule_leaves_at_once_and_comes_back_with_the_reason_when_that_is_refused()
    {
        UseLanguage("en");
        TaskCompletionSource<object?> deleting = Server.Hold<IRuleService>(service => service.DeleteRuleAsync(default, default));
        IRenderedComponent<ProjectRulesPage> page = ShowRules();
        page.Find($"#rule-actions-{STARTS}-button").Click();

        page.Find($"#rule-delete-{STARTS}-confirm").Click();

        page.WaitForAssertion(() => Assert.Empty(page.FindAll($"#rule-{STARTS}")));
        deleting.SetException(new RefusedException(Refusal.UnknownRule));
        page.WaitForAssertion(() => Assert.Single(page.FindAll($"#rule-{STARTS}")));
        Assert.NotEmpty(page.FindAll("[role=alert]"));
    }

    [Theory]
    [InlineData("en", "Switch off")]
    [InlineData("ar", "إيقاف")]
    public void Deleting_asks_first_and_offers_to_switch_off_instead(string code, string switchOff)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectRulesPage> page = ShowRules();
        page.Find($"#rule-actions-{CLOSES}-button").Click();
        Assert.Contains("Close finished work", page.Find($"#rule-delete-{CLOSES}-dialog p").TextContent);
        IElement instead = page.Find($"#rule-delete-{CLOSES}-switch-off");
        Assert.Equal(switchOff, instead.TextContent);

        instead.Click();

        Assert.False(Assert.Single(Server.Sent<IRuleService, RuleSwitchForm>(service => service.SetOnAsync(default!, default))).IsOn);
        Assert.Empty(Deleted());
        page.Find($"#rule-actions-{STARTS}-button").Click();
        Assert.Empty(page.FindAll($"#rule-delete-{STARTS}-switch-off"));
        page.Find($"#rule-delete-{STARTS}-confirm").Click();
        Assert.Equal([STARTS], Deleted());
    }

    [Theory]
    [InlineData("en", "On", "Off")]
    [InlineData("ar", "مفعّلة", "متوقفة")]
    public void Whoever_only_reads_the_project_sees_the_rules_and_their_steps_without_controls(string code, string on, string off)
    {
        UseLanguage(code);
        Answer(RULES with { CanChange = false });
        IRenderedComponent<ProjectRulesPage> page = ShowRules();

        Assert.Equal((on, off), (page.Find($"#rule-state-{CLOSES}").TextContent, page.Find($"#rule-state-{STARTS}").TextContent));
        Assert.Empty(page.FindAll("#new-rule, .dropdown, .toggle, .drag-handle, #rules button"));
        Assert.False(_dragging.IsDragging);

        IRenderedComponent<RulePage> rule = ShowRule(CLOSES);
        Assert.Equal(4, rule.FindAll(".rule-step").Count);
        Assert.Equal(on, rule.Find($"#rule-state-{CLOSES}").TextContent);
        Assert.Empty(rule.FindAll("form, input, #rule-steps button"));
    }

    [Theory]
    [InlineData("en", "This project is completed, so its rules wait until it is reopened.", "No rules yet.", "There can be at most 50 rules here.")]
    [InlineData("ar", "هذا المشروع مكتمل، لذا تنتظر قواعده حتى يُعاد فتحه.", "لا قواعد بعد.", "لا يزيد عدد القواعد هنا على 50 قاعدة.")]
    public void The_page_says_when_rules_wait_when_there_are_none_and_when_there_is_no_room(string code, string paused, string none, string full)
    {
        UseLanguage(code);
        Answer(RULES with { IsPaused = true, Rules = [] });
        IRenderedComponent<ProjectRulesPage> page = ShowRules();
        Assert.Equal(paused, page.Find("#rules-paused").TextContent);
        Assert.Equal(none, page.Find("#no-rules").TextContent.Trim());

        Answer(RULES with { Rules = Enumerable.Range(1, Rule.MAX_PER_HOLDER).Select(id => STARTING with { Id = id }).ToList() });
        page = ShowRules();
        Assert.Equal(full, page.Find("#rules-full").TextContent);
        Assert.Empty(page.FindAll("#new-rule"));
    }

    [Theory]
    [InlineData("en", "Choose what starts it", "Choose what is still missing first.", "A task gets the status Approved", "Save and switch on")]
    [InlineData("ar", "اختر ما يشغّلها", "اختر ما ينقص أولًا.", "تأخذ مهمة الحالة «معتمدة»", "حفظ وتفعيل")]
    public void A_new_rule_is_made_step_by_step_and_saved_once_nothing_is_missing(string code, string choose, string missing, string gets, string save)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = ShowRule(null);
        Assert.Contains(choose, page.Find("#rule-trigger").TextContent);
        Assert.Equal(save, page.Find("#rule-builder .form-submit").TextContent);
        page.Find("#rule-name").Change("Approved is done");

        page.Find("#rule-builder").Submit();

        Assert.Empty(Saved());
        Assert.Equal([missing, missing], page.FindAll("#rule-steps [role=alert]").Select(alert => alert.TextContent));
        page.Find("#rule-choice-RuleTriggerKindStatusSetChosen").Click();
        Assert.Single(page.FindAll("#rule-steps [role=alert]"));
        PickStatus(page, WorkStatus.Approved);
        Assert.Contains(gets, page.Find("#rule-trigger").TextContent);
        page.Find("#rule-action-0").Click();
        page.Find("#rule-choice-RuleActionKindMoveToSection").Click();
        page.Find("#rule-action-section").Change("2");
        page.Find("#rule-builder").Submit();

        RuleForm sent = Assert.Single(Saved());
        Assert.Equal((DefaultServerAnswers.LAUNCH, null, "Approved is done"), (sent.Holder.ProjectId, sent.RuleId, sent.Name));
        Assert.Equal(new RuleTrigger(RuleTriggerKind.StatusSet, RuleTriggerChoice.Chosen, null, WorkStatus.Approved), sent.Trigger.ToTrigger());
        Assert.Equal((RuleActionKind.MoveToSection, DONE), (sent.Actions[0].Kind, sent.Actions[0].SectionId));
        page.WaitForAssertion(() => Assert.EndsWith("/projects/1/rules", Navigation.Uri));
        Assert.Empty(_elements.OpenedDialogs);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Then 1", "Changes saved.")]
    [InlineData("ar", "عندها 1", "تم حفظ التغييرات.")]
    public async Task The_actions_of_a_rule_are_added_ordered_and_removed(string code, string first, string saved)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = ShowRule(CLOSES);
        Assert.Contains(first, page.Find("#rule-action-0").TextContent);

        page.Find("#add-rule-action").Click();
        page.Find("#rule-choice-RuleActionKindSetStatus").Click();
        PickStatus(page, WorkStatus.InProgress);
        page.Find("#rule-action-menu-2-button").Click();
        page.Find("#rule-action-up-2").Click();
        await _dragging.DropAsync(new ItemDrop(0, null, 3));
        await page.WaitForElement("#rule-action-menu-0-button").ClickAsync();
        page.Find("#rule-action-remove-0").Click();
        page.Find("#rule-action-handle-1").KeyDown("ArrowUp");
        page.Find("#rule-builder").Submit();

        Assert.Equal([(RuleActionKind.SetStatus, WorkStatus.Done), (RuleActionKind.MoveToSection, (WorkStatus?)null)], Assert.Single(Saved()).Actions.Select(action => (action.Kind!.Value, action.Status)));
        Assert.Equal("rule-action-handle-0", _elements.Focused[^1]);
        Assert.Equal(saved, page.WaitForElement("#rule-saved").TextContent);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "More actions for \u2068Close finished work\u2069", "More actions for \u2068Then 2\u2069")]
    [InlineData("ar", "مزيد من الإجراءات على \u2068Close finished work\u2069", "مزيد من الإجراءات على \u2068عندها 2\u2069")]
    public void Each_menu_is_named_by_its_rule_or_step(string code, string ofRule, string ofStep)
    {
        UseLanguage(code);

        Assert.Equal(ofRule, ShowRules().Find($"#rule-actions-{CLOSES}-button").GetAttribute("aria-label"));
        Assert.Equal(ofStep, ShowRule(CLOSES).Find("#rule-action-menu-1-button").GetAttribute("aria-label"));
    }

    [Theory]
    [InlineData("en", "Leave without saving?")]
    [InlineData("ar", "المغادرة دون حفظ؟")]
    public void Leaving_a_changed_rule_asks_first(string code, string asks)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = ShowRule(CLOSES);
        Navigation.NavigateTo("/projects/1/rules/81");
        page.Find("#rule-name").Change("Another name");

        Navigation.NavigateTo("/projects/1/rules");

        Assert.EndsWith("/rules/81", Navigation.Uri);
        Assert.Equal(["leave-unsaved-dialog"], _elements.OpenedDialogs);
        Assert.Equal(asks, page.Find("#leave-unsaved-dialog-title").TextContent);
        page.Find("#leave-unsaved").Click();
        Assert.EndsWith("/projects/1/rules", Navigation.Uri);
    }

    [Theory]
    [InlineData("en", "This section no longer exists. Reload the page.")]
    [InlineData("ar", "هذا القسم لم يعد موجودًا. أعد تحميل الصفحة.")]
    public void A_refused_rule_keeps_what_was_chosen_and_still_asks_before_leaving(string code, string refused)
    {
        UseLanguage(code);
        Server.Refuse<IRuleService, SavedRule>(service => service.SaveRuleAsync(default!, default), Refusal.UnknownSection);
        IRenderedComponent<RulePage> page = ShowRule(CLOSES);
        page.Find("#rule-name").Change("Another name");

        page.Find("#rule-builder").Submit();

        page.WaitForAssertion(() => Assert.Contains(refused, page.Find("#rule-builder").TextContent));
        Assert.Equal("Another name", page.Find("#rule-name").GetAttribute("value"));
        Navigation.NavigateTo("/projects");
        Assert.Equal(["leave-unsaved-dialog"], _elements.OpenedDialogs);
    }

    /// <summary>Picks <paramref name="status" /> in the open pane by its place among the statuses offered, which follow the words that ask for one.</summary>
    private static void PickStatus(IRenderedComponent<RulePage> page, WorkStatus status)
    {
        List<WorkStatus> offered = page.FindAll("#rule-action-status").Count > 0 ? RuleStatuses.Settable.ToList() : Enum.GetValues<WorkStatus>().ToList();
        Assert.Equal(offered.Count + 1, page.FindAll("#rule-pane option").Count);
        page.Find("#rule-pane select").Change((offered.IndexOf(status) + 1).ToString());
    }

    private void Answer(ProjectRules rules)
    {
        Server.Answer<IRuleService, ProjectRules>(service => service.GetRulesAsync(0, default), rules);
        Server.Answer<IRuleService, RuleChoices>(service => service.GetRuleChoicesAsync(0, null, default), rules.Choices);
    }

    private IReadOnlyList<RuleForm> Saved() => Server.Sent<IRuleService, RuleForm>(service => service.SaveRuleAsync(default!, default));

    private IReadOnlyList<long> Deleted() => Server.Sent<IRuleService, long>(service => service.DeleteRuleAsync(0, default));

    private IRenderedComponent<ProjectRulesPage> ShowRules() => Render<ProjectRulesPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH));

    private IRenderedComponent<RulePage> ShowRule(long? ruleId) =>
        Render<RulePage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH).Add(page => page.RuleId, ruleId));
}
