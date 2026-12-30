using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Search;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Undo;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>The Branches of a Rule where it is made, listed, read and run.</summary>
public sealed class RuleBranchScreenTests : RuleScreenContextBase
{
    private const long SORT = 81;
    private const long DOING = 31;
    private const long GONE = 99;

    private static readonly RuleEffect DONE = new(RuleActionKind.SetStatus, null, WorkStatus.Done);
    private static readonly RuleEffect STARTED = new(RuleActionKind.SetStatus, null, WorkStatus.InProgress);
    private static readonly RuleEffect TO_DOING = new(RuleActionKind.MoveToSection, DOING, null);

    /// <summary>First actions, then If (Red) with If (Poster) and Otherwise in it, Otherwise if (Blue) and Otherwise.</summary>
    private static readonly RuleView SORTING = new(SORT, "Sort", IsOn: true, new RuleTrigger(RuleTriggerKind.AddedToProject, RuleTriggerChoice.Any, null, null), [STARTED])
    {
        Branches =
        [
            new RuleBranchView(1, false, Named("Red"), [DONE, TO_DOING], [new RuleBranchView(2, false, Named("Poster"), [DONE], [new RuleBranchView(3, false, Named("Large"), [TO_DOING], []) { Id = IdOf(3) }]) { Id = IdOf(2) }, new RuleBranchView(4, true, null, [], []) { Id = IdOf(4) }]) { Id = IdOf(1) },
            new RuleBranchView(5, false, Named("Blue"), [TO_DOING], []) { Id = IdOf(5) },
            new RuleBranchView(6, true, null, [STARTED], []) { Id = IdOf(6) },
        ],
    };

    private readonly StubBrowserDragging _dragging = new();
    private readonly List<UndoOffer> _offers = [];

    public RuleBranchScreenTests()
    {
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Answer(SORTING);
    }

    [Theory]
    [InlineData("en", "If", "Otherwise", "None of the above matches", "Choose the conditions")]
    [InlineData("ar", "إذا", "وإلا", "لم يطابق شيء مما سبق", "اختر الشروط")]
    public void Add_branches_makes_If_with_the_action_still_to_choose_and_Otherwise(string code, string first, string otherwise, string none, string choose)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = ShowNew();

        page.Find("#add-rule-branches").Click();

        Assert.Equal([first, otherwise], page.FindAll(".rule-step.is-branch .rule-step-order").Select(order => order.TextContent.Trim()));
        Assert.Contains(choose, page.Find("#rule-branch-1").TextContent, StringComparison.Ordinal);
        Assert.Contains(none, page.Find("#rule-branch-2").TextContent, StringComparison.Ordinal);
        Assert.Equal((first, "true"), (page.Find("#rule-pane h2").TextContent, page.Find("#rule-branch-1").GetAttribute("aria-pressed")));
        Assert.Single(page.FindAll("#rule-branch-inside-1 #rule-action-0"));
        Assert.Empty(page.FindAll("#add-rule-branches"));
        Assert.Equal("DIV", page.Find("#rule-branch-2").TagName);
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_rule_with_branches_is_saved_as_it_is_shown(string code)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = Show();

        page.Find("#add-rule-otherwise-if").Click();
        Assert.Equal("true", page.Find("#rule-branch-6").GetAttribute("aria-pressed"));
        page.Find("#rule-builder").Submit();

        Assert.NotEmpty(page.FindAll("#rule-branch-6-refusal"));
        Assert.Empty(Server.Sent<IRuleService, RuleForm>(service => service.SaveRuleAsync(default!, default)));

        page.Find("#rule-branch-menu-6-button").Click();
        page.Find("#rule-branch-remove-6").Click();
        page.Find("#rule-branch-menu-5-button").Click();
        page.Find("#rule-branch-up-5").Click();
        page.Find("#add-rule-action-2").Click();
        page.Find("#rule-builder").Submit();
        Assert.NotEmpty(page.FindAll("#rule-action-4-refusal"));
        page.Find("#rule-action-menu-4-button").Click();
        page.Find("#rule-action-remove-4").Click();
        page.Find("#rule-builder").Submit();

        RuleForm saved = Saved();
        Assert.Equal([false, false, true], saved.Branches.Select(branch => branch.IsOtherwise));
        Assert.Equal(["Blue", "Red"], saved.Branches.Take(2).Select(branch => branch.Conditions!.Conditions[0].Values[0]));
        Assert.Equal(7, saved.AllActions.Count);
    }

    [Theory]
    [InlineData("en", "Branch removed, with everything in it")]
    [InlineData("ar", "أُزيل الفرع وكل ما فيه")]
    public async Task Removing_a_branch_takes_everything_in_it_and_undoing_puts_it_back(string code, string words)
    {
        UseLanguage(code);
        FollowOffers();
        IRenderedComponent<RulePage> page = Show();
        page.Find("#rule-action-1").Click();

        page.Find("#rule-branch-menu-1-button").Click();
        page.Find("#rule-branch-remove-1").Click();

        Assert.Equal(2, page.FindAll(".rule-step.is-branch").Count);
        Assert.Empty(page.FindAll("#rule-pane"));
        UndoOffer offer = Assert.Single(_offers);
        Assert.Equal(words, offer.Words);
        await page.InvokeAsync(() => offer.PutBack!());
        Assert.Equal(6, page.FindAll(".rule-step.is-branch").Count);
        await Assert.ThrowsAsync<RefusedException>(() => page.InvokeAsync(() => offer.PutBack!()));
    }

    [Fact]
    public void Removing_the_last_branch_with_conditions_removes_Otherwise_with_it()
    {
        FollowOffers();
        IRenderedComponent<RulePage> page = Show();

        page.Find("#rule-branch-menu-2-button").Click();
        page.Find("#rule-branch-remove-2").Click();

        Assert.Equal(3, page.FindAll(".rule-step.is-branch").Count);
        Assert.Equal("Branches removed, with everything in them", Assert.Single(_offers).Words);
        Assert.Single(page.FindAll("#add-rule-branches-1"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_duplicate_lands_right_below_and_Otherwise_stays_last(string code)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = Show();

        page.Find("#rule-branch-menu-5-button").Click();
        Assert.True(page.Find("#rule-branch-down-5").HasAttribute("disabled"));
        page.Find("#rule-branch-duplicate-5").Click();
        page.Find("#rule-branch-menu-7-button").Click();
        Assert.Empty(page.FindAll("#rule-branch-up-7, #rule-branch-down-7, #rule-branch-duplicate-7"));
        page.Find("#rule-builder").Submit();

        Assert.Equal(["Red", "Blue", "Blue", null], Saved().Branches.Select(branch => branch.Conditions?.Conditions[0].Values[0]));
        Assert.Equal([null, null, IdOf(5), null], Saved().Branches.Select(branch => branch.CopyOf));
        Assert.Equal(4, Saved().Branches.Select(branch => branch.Id).Distinct().Count());
    }

    [Theory]
    [InlineData("en", "4 actions, 3 branches inside")]
    [InlineData("ar", "4 إجراءات، 3 فروع بداخله")]
    public void A_folded_branch_counts_what_it_holds_until_a_mark_in_it_is_opened(string code, string holds)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = Show();
        page.Find("#add-rule-action-2").Click();
        page.Find("#rule-action-menu-4-button").Click();
        page.Find("#rule-action-remove-4").Click();

        page.Find("#rule-branch-fold-1").Click();

        Assert.Equal("false", page.Find("#rule-branch-fold-1").GetAttribute("aria-expanded"));
        Assert.Equal(holds, Plain(page.Find("#rule-branch-holds-1")));
        Assert.Empty(page.FindAll("#rule-branch-inside-1"));
        page.Find("#rule-branch-fold-1").Click();
        page.Find("#add-rule-action-3").Click();
        page.Find("#rule-name").Change("Sort out");
        page.Find("#rule-action-1").Click();
        page.Find("#rule-branch-fold-1").Click();
        page.Find("#rule-builder").Submit();
        Assert.Equal("true", page.Find("#rule-action-5").GetAttribute("aria-pressed"));
    }

    [Theory]
    [InlineData("en", "Branches go no deeper than three levels.", "A set can have at most 10 branches, Otherwise included.", "A rule can have at most 20 actions.")]
    [InlineData("ar", "لا تتجاوز الفروع ثلاثة مستويات.", "لا تزيد المجموعة على 10 فروع، ومنها «وإلا».", "لا تزيد القاعدة على 20 إجراءً.")]
    public void The_builder_says_what_the_limits_are_when_they_are_reached(string code, string deep, string full, string many)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = Show();

        Assert.Equal(deep, page.Find("#rule-branches-deep-3").TextContent);
        Assert.Empty(page.FindAll("#add-rule-branches-3"));
        for (int count = SORTING.Branches.Count; count < RuleBranches.MAX_IN_SET; count++)
            page.Find("#add-rule-otherwise-if").Click();

        Assert.Equal(full, page.Find("#rule-branches-full").TextContent);
        for (int count = 7; count < Rule.MAX_ACTIONS; count++)
            page.Find("#add-rule-action").Click();

        Assert.Equal(many, page.Find("#rule-actions-full").TextContent);
        Assert.Empty(page.FindAll("[id^='add-rule-action']"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task Actions_move_by_handle_menu_and_dragging_within_their_own_list(string code)
    {
        UseLanguage(code);
        Answer(SORTING with { Actions = [], Branches = [new RuleBranchView(1, false, Named("Red"), [DONE, TO_DOING], []) { Id = IdOf(1) }, new RuleBranchView(2, true, null, [], []) { Id = IdOf(2) }] });
        IRenderedComponent<RulePage> page = Show();

        page.Find("#rule-action-handle-0").KeyDown("ArrowUp");
        page.Find("#rule-action-handle-0").KeyDown("ArrowDown");
        Assert.Contains("Doing", page.Find("#rule-action-0").TextContent, StringComparison.Ordinal);

        await _dragging.DropAsync(new ItemDrop(1, null, 1));
        page.Find("#rule-builder").Submit();
        Assert.Equal([RuleActionKind.SetStatus, RuleActionKind.MoveToSection], Saved().Branches[0].Actions.Select(action => action.Kind));
    }

    [Theory]
    [InlineData("en", "More actions for Then 2 (If 1)", "More actions for Otherwise if 2", "Add action (If 1.1)")]
    [InlineData("ar", "مزيد من الإجراءات على عندها 2 (إذا 1)", "وإلا إذا 2", "إضافة إجراء (إذا 1.1)")]
    public void Every_control_of_a_branch_has_a_name_of_its_own(string code, string ofAction, string ofBranch, string adds)
    {
        UseLanguage(code);
        IRenderedComponent<RulePage> page = Show();

        Assert.Contains(ofAction, NameOf(page.Find("#rule-action-menu-2-button")), StringComparison.Ordinal);
        Assert.Contains(ofBranch, NameOf(page.Find("#rule-branch-menu-5-button")), StringComparison.Ordinal);
        Assert.Equal(adds, NameOf(page.Find("#add-rule-action-2")));
        List<string> names = page.FindAll("#rule-steps button[aria-label]").Select(NameOf).ToList();
        Assert.Equal(names.Distinct(), names);
    }

    [Theory]
    [InlineData("en", "Otherwise if 2:", "Then 2 (If 1):")]
    [InlineData("ar", "وإلا إذا 2:", "عندها 2 (إذا 1):")]
    public void Needs_fixing_names_and_marks_the_branch_and_the_action(string code, string branch, string action)
    {
        UseLanguage(code);
        FilterGroup there = new() { Conditions = [new FilterCondition { Field = FilterField.Section, Operator = FilterOperator.Is, Values = [$"{GONE}"], IsUnavailable = true }] };
        RuleFault[] faults = [new(RulePart.OfBranch(5).About(RuleThing.Section, GONE), RuleFaultReason.Removed, "Old"), new(RulePart.Of(RuleStepKind.Action, 3).About(RuleThing.Section, DOING), RuleFaultReason.Removed, "Doing")];
        Answer(SORTING with { Branches = [SORTING.Branches[0], SORTING.Branches[1] with { Conditions = there }, SORTING.Branches[2]], Faults = faults });
        IRenderedComponent<RulePage> page = Show();

        Assert.Equal([branch, action], page.FindAll("#rule-faults .rule-joiner").Select(Plain));
        Assert.Single(page.FindAll("#rule-branch-5-fixing"));
        Assert.Empty(page.FindAll("#rule-branch-1-fixing"));
        Assert.Single(page.FindAll("#rule-action-2 .rule-fault"));
        page.Find("#rule-branch-fold-1").Click();
        Assert.Single(page.FindAll("#rule-branch-holds-1 .badge"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_custom_field_just_chosen_in_a_branch_needs_no_fixing(string code)
    {
        UseLanguage(code);
        FilterGroup chosen = new() { Conditions = [new FilterCondition { Field = FilterField.CustomField, CustomName = "Size", CustomKind = CustomFieldKind.Text, Operator = FilterOperator.IsEmpty }] };
        Answer(SORTING with { Branches = [SORTING.Branches[0] with { Branches = [SORTING.Branches[0].Branches[0] with { Conditions = chosen }, SORTING.Branches[0].Branches[1]] }, .. SORTING.Branches.Skip(1)] });
        IRenderedComponent<RulePage> page = Show();

        Assert.Empty(page.FindAll("#rule-branch-2-fixing"));
        page.Find("#rule-branch-fold-1").Click();
        Assert.Empty(page.FindAll("#rule-branch-holds-1 .badge"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_names_of_all_conditions_are_asked_for_within_the_limits_of_a_filter(string code)
    {
        UseLanguage(code);
        FilterGroup inner = new() { IsAny = true, Groups = [new FilterGroup { Conditions = [Section(DOING)] }], Conditions = [Section(SORT)] };
        FilterGroup deep = new() { Groups = [inner], Conditions = [Section(DOING)] };
        FilterGroup wide = new() { Conditions = [.. Enumerable.Repeat(0, 30).Select(_ => Section(GONE))] };
        Assert.All([deep, wide], conditions => Assert.True(FilterRules.IsValid(conditions)));
        Server.Answer<ISearchService, SearchNameForm, SearchNames>(service => service.NameAsync(default!, default), asked =>
        {
            FilterGroup[] filters = [.. asked.MoreFilters, .. asked.Where is null ? [] : new[] { asked.Where }];
            Assert.All(filters, filter => FilterRules.Enforce(filter));
            return new SearchNames(filters.SelectMany(filter => filter.NamedIds(FilterValueType.Section)).Distinct().Select(id => new SearchName(FilterValueType.Section, id, $"Section {id}")).ToList());
        });
        Answer(SORTING with { Conditions = deep, Branches = [SORTING.Branches[1] with { Conditions = wide }, SORTING.Branches[1] with { Id = Guid.NewGuid(), Conditions = wide }, SORTING.Branches[2]] });

        IRenderedComponent<RulePage> page = Show();

        Assert.Contains($"Section {SORT}", page.Find("#rule-conditions").TextContent, StringComparison.Ordinal);
        Assert.Contains($"Section {GONE}", page.Find("#rule-branch-2").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "2 actions, 1 branch inside", "No actions: does nothing")]
    [InlineData("ar", "إجراءان، فرع واحد بداخله", "بلا إجراءات: لا يحدث شيء")]
    public void The_list_writes_two_levels_out_and_counts_what_is_deeper(string code, string deeper, string nothing)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectRulesPage> page = Render<ProjectRulesPage>(parameters => parameters.Add(rules => rules.ProjectId, DefaultServerAnswers.LAUNCH));

        Assert.Equal(5, page.FindAll(".rule-does .rule-branch-if").Count);
        Assert.Equal([deeper, nothing], page.FindAll(".rule-does .rule-branch-does > .text-muted").Select(Plain));
        Assert.DoesNotContain("Large", page.Find(".rule-does").TextContent, StringComparison.Ordinal);
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Whoever_only_reads_a_rule_sees_its_branches_and_may_fold_them(string code)
    {
        UseLanguage(code);
        Answer(SORTING, canChange: false);
        IRenderedComponent<RulePage> page = Show();

        Assert.Equal(6, page.FindAll(".rule-step.is-branch").Count);
        Assert.Empty(page.FindAll("[id^='add-rule'], [id^='rule-branch-menu']"));
        page.Find("#rule-branch-fold-1").Click();
        Assert.Equal(3, page.FindAll(".rule-step.is-branch").Count);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "If", "Otherwise", "No branch matched")]
    [InlineData("ar", "إذا", "وإلا", "لم يطابق أي فرع")]
    public void A_run_shows_the_branches_taken_before_what_was_done(string code, string first, string otherwise, string none)
    {
        UseLanguage(code);
        RuleRunView run = new(1, new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero), RuleRunTask.PRIVATE, RuleTriggerKind.AddedToProject, null, [new RuleRunActionView(1, false, DONE, null)])
        {
            Route = new RuleRouteView([new RuleRouteStepView(RuleBranchKind.If, Named("Red")), new RuleRouteStepView(RuleBranchKind.Otherwise, null)], true),
        };
        Server.Answer<IRuleService, RuleRunList>(service => service.GetRunsAsync(default!, default), new RuleRunList(2, [run, run with { Id = 2, Route = null }], RuleChoices.NONE, new SearchNames([])));
        IRenderedComponent<RulePage> page = Show();
        page.Find("#rule-runs-tab").Click();

        IElement[] route = Assert.Single(page.FindAll(".run-route")).QuerySelectorAll("li").ToArray();
        Assert.Equal([first, otherwise], route.Take(2).Select(step => step.QuerySelector(".rule-joiner")!.TextContent));
        Assert.Contains("Red", route[0].TextContent, StringComparison.Ordinal);
        Assert.Equal(none, route[2].TextContent);
        AssertFitsAPhone(page);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            Services.GetRequiredService<IUndoOffers>().Offered -= Keep;

        base.Dispose(disposing);
    }

    private static Guid IdOf(int position) => new(position, 0, 0, [0, 0, 0, 0, 0, 0, 0, 0]);

    private static FilterCondition Section(long id) => new() { Field = FilterField.Section, Operator = FilterOperator.Is, Values = [$"{id}"] };

    private static FilterGroup Named(string word) => new() { Conditions = [new FilterCondition { Field = FilterField.Name, Operator = FilterOperator.Contains, Values = [word] }] };

    /// <summary>The words of <paramref name="element" /> without the signs that isolate text from what is around it.</summary>
    private static string Plain(IElement element) => Plain(element.TextContent);

    private static string Plain(string text) => string.Join(' ', text.Replace("\u2068", string.Empty, StringComparison.Ordinal).Replace("\u2069", string.Empty, StringComparison.Ordinal).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string NameOf(IElement control) => Plain(control.GetAttribute("aria-label")!);

    private void FollowOffers() => Services.GetRequiredService<IUndoOffers>().Offered += Keep;

    private void Keep(object? sender, UndoOffer offer) => _offers.Add(offer);

    private void Answer(RuleView rule, bool canChange = true)
    {
        RuleChoices choices = RuleChoices.NONE with { Sections = [new RuleSection(DOING, "Doing")] };
        Server.Answer<IRuleService, ProjectRules>(service => service.GetRulesAsync(0, default), new ProjectRules(RuleHolder.OfProject(DefaultServerAnswers.LAUNCH), "Launch", canChange, IsPaused: false, choices, [rule]));
        Server.Answer<IRuleService, RuleChoices>(service => service.GetRuleChoicesAsync(0, null, default), choices);
    }

    private IRenderedComponent<RulePage> Show() => Render<RulePage>(parameters => parameters.Add(rule => rule.ProjectId, DefaultServerAnswers.LAUNCH).Add(rule => rule.RuleId, SORT));

    private IRenderedComponent<RulePage> ShowNew() => Render<RulePage>(parameters => parameters.Add(rule => rule.ProjectId, DefaultServerAnswers.LAUNCH));
}
