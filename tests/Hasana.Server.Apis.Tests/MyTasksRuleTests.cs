using Hasana.Application.Filtering;
using Hasana.Application.Inbox;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.MyWork;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>The Rules a person keeps on their My Tasks: who reads and changes them, what they may name, and what happens while a section they move to is gone.</summary>
public sealed class MyTasksRuleTests(PostgresContainer postgres) : MyTasksRuleTestsBase(postgres)
{
    [Fact]
    public async Task Only_the_person_reads_and_changes_their_rules_which_no_history_tells_of()
    {
        long today = await AddSectionAsync(Cast.Mona, "Today");
        long rule = await MakeAsync((Cast.Mona, "New", NewlyMine), To(today));
        await MakeAsync((Cast.Sami, "Sami's", NewlyMine), ToRecent);

        RuleView mine = Assert.Single(await MineAsync(Cast.Mona));
        Assert.Equal(("New", true, false, false), (mine.Name, mine.IsOn, mine.CanRunOnSubtasks, mine.CanBeSetOffByRules));
        foreach (TestWorkspace.Member other in new[] { Cast.Sami, Cast.Workspace.Admin })
        {
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownRule, () => Rules.MakeAsync(other, FormOf((Cast.Mona, "Mine", NewlyMine), ToRecent)));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownRule, () => Rules.Of(other).GetRunsAsync(new RuleRunsQuery { RuleId = rule }, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownRule, () => Rules.Of(other).SetOnAsync(new RuleSwitchForm { RuleId = rule }, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownRule, () => Rules.Of(other).DeleteRuleAsync(rule, Ct));
        }

        await Rules.Of(Cast.Mona).SetOnAsync(new RuleSwitchForm { RuleId = rule }, Ct);
        await Rules.Of(Cast.Mona).DuplicateRuleAsync(new DuplicateRuleForm { RuleId = rule, Name = "Copy" }, Ct);
        await Rules.Of(Cast.Mona).DeleteRuleAsync(rule, Ct);
        Assert.Equal([("Copy", false)], (await MineAsync(Cast.Mona)).Select(item => (item.Name, item.IsOn)));
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        Assert.False(await db.ProjectActivities.AnyAsync(entry => entry.RuleId != null, Ct));
        Assert.False(await db.TaskActivities.AnyAsync(entry => entry.RuleId != null, Ct));
    }

    [Fact]
    public async Task A_rule_moves_to_a_section_of_the_persons_own_and_does_nothing_else()
    {
        long today = await AddSectionAsync(Cast.Mona, "Today");
        long samis = await AddSectionAsync(Cast.Sami, "Sami's");
        long removed = await AddSectionAsync(Cast.Mona, "Removed");
        await Work(Cast.Mona).RemoveSectionAsync(removed, Ct);

        await AssertRefusedAsync((Refusal.UnknownSection, NewlyMine), To(samis));
        await AssertRefusedAsync((Refusal.UnknownSection, NewlyMine), To(removed));
        await AssertRefusedAsync((Refusal.IncompleteRule, NewlyMine));
        await AssertRefusedAsync((Refusal.RuleStepNotAllowed, NewlyMine), To(today), ToRecent);
        await AssertRefusedAsync((Refusal.RuleStepNotAllowed, NewlyMine), RuleCast.Set(WorkStatus.Done));
        await AssertRefusedAsync((Refusal.RuleStepNotAllowed, RuleCast.Added), To(today));
        await TestWorkspace.AssertRefusedAsync(Refusal.RuleStepNotAllowed, () => Rules.MakeAsync(("Project", RuleCast.Added), To(today)));
        await TestWorkspace.AssertRefusedAsync(Refusal.RuleStepNotAllowed, () => Rules.MakeAsync(("Project", NewlyMine), RuleCast.Set(WorkStatus.Done)));

        RuleChoices choices = await Rules.Of(Cast.Mona).GetMyRuleChoicesAsync(null, Ct);
        Assert.Equal(["Today"], choices.Sections.Select(section => section.Name));
        Assert.Empty(choices.Assignees);

        async Task AssertRefusedAsync((Refusal Reason, RuleTriggerForm Trigger) refused, params RuleActionForm[] actions) =>
            await TestWorkspace.AssertRefusedAsync(refused.Reason, () => MakeAsync((Cast.Mona, "New", refused.Trigger), actions));
    }

    [Fact]
    public async Task Each_list_of_a_persons_rule_holds_its_one_action_or_branches()
    {
        (long red, long other) = (await AddSectionAsync(Cast.Mona, "Red"), await AddSectionAsync(Cast.Mona, "Other"));
        RuleForm form = FormOf((Cast.Mona, "Sort", NewlyMine));
        form.Branches = [BranchCast.Named("Red", To(red)), BranchCast.Otherwise().With(BranchCast.Named("Blue"), BranchCast.Otherwise(To(other)))];
        await Rules.MakeAsync(Cast.Mona, form);
        (long redTask, long plain) = (await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Red"), await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch"));
        foreach (long task in new[] { redTask, plain })
            await Cast.Sami.AssignAsync(task, Cast.Mona.Id);

        Assert.Equal(("Red", "Other"), (await PlaceAsync(Cast.Mona, redTask), await PlaceAsync(Cast.Mona, plain)));

        RuleForm both = FormOf((Cast.Mona, "Both", NewlyMine), ToRecent);
        both.Branches = [BranchCast.Named("Red", To(red))];
        await TestWorkspace.AssertRefusedAsync(Refusal.RuleStepNotAllowed, () => Rules.MakeAsync(Cast.Mona, both));
        (both.Actions, both.Branches) = ([], [BranchCast.Named("Red", To(red), ToRecent)]);
        await TestWorkspace.AssertRefusedAsync(Refusal.RuleStepNotAllowed, () => Rules.MakeAsync(Cast.Mona, both));
    }

    [Fact]
    public async Task A_person_keeps_at_most_50_rules()
    {
        for (int count = 0; count < Rule.MAX_PER_HOLDER; count++)
            await MakeAsync((Cast.Mona, $"Rule {count}", NewlyMine), ToRecent);

        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyRules, () => MakeAsync((Cast.Mona, "Another", NewlyMine), ToRecent));
        await MakeAsync((Cast.Sami, "Sami's", NewlyMine), ToRecent);
    }

    [Fact]
    public async Task A_condition_counts_the_persons_open_tasks_and_what_they_review()
    {
        long own = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Sketch");
        long reviewed = await Cast.Sami.QuickAddOwnAsync(Cast.ProjectId, "Sketch too");
        await Cast.Sami.QuickAddOwnAsync(Cast.ProjectId, "Sketch of others");
        await Cast.Sami.RequestApprovalAsync(reviewed, Cast.Mona);
        FilterGroup named = new() { Conditions = [new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.Is, Values = [nameof(WorkStatus.ToDo)] }] };

        Assert.Equal(2, await CountAsync(null));
        Assert.Equal(1, await CountAsync(named));
        await SetAsync(Cast.Mona, (own, WorkStatus.Done));
        Assert.Equal(1, await CountAsync(null));

        async Task<int?> CountAsync(FilterGroup? conditions) =>
            (await Rules.Of(Cast.Mona).CountMatchesAsync(new RuleMatchForm { Holder = RuleHolder.OfPerson(Cast.Mona.Id), Conditions = conditions }, Ct)).Count;
    }

    [Fact]
    public async Task Removing_a_section_names_the_rules_that_need_fixing_and_undoing_it_repairs_them_untold()
    {
        long today = await AddSectionAsync(Cast.Mona, "Today");
        await MakeAsync((Cast.Mona, "Second", NewlyMine), To(today));
        await MakeAsync((Cast.Mona, "Recent", NewlyMine), ToRecent);
        await MakeAsync((Cast.Mona, "Third", NewlyMine), To(today));

        Assert.Equal(["Second", "Third"], await Work(Cast.Mona).RemoveSectionAsync(today, Ct));
        Assert.Equal([1, 0, 1], (await MineAsync(Cast.Mona)).Select(rule => rule.Faults.Count));
        await Work(Cast.Mona).RestoreSectionAsync(today, Ct);

        Assert.All(await MineAsync(Cast.Mona), rule => Assert.Empty(rule.Faults));
        await ExpireAsync<MyTaskSectionExpiry>();
        Assert.Empty(await ToldAsync(Cast.Mona));
    }

    [Fact]
    public async Task The_person_alone_is_told_once_of_a_rule_whose_section_is_gone_for_good()
    {
        long today = await AddSectionAsync(Cast.Mona, "Today");
        long rule = await MakeAsync((Cast.Mona, "New", NewlyMine), To(today));
        await Work(Cast.Mona).RemoveSectionAsync(today, Ct);
        await Rules.RunAsync();
        Assert.Empty(await ToldAsync(Cast.Mona));

        await ExpireAsync<MyTaskSectionExpiry>();

        InboxItemView told = Assert.Single(await ToldAsync(Cast.Mona));
        Assert.Equal((rule, null, null), (told.AboutRuleId, told.ProjectId, told.TeamId));
        Assert.Contains("New", told.Text);
        Assert.Contains("My Tasks", told.Text);
        Assert.Empty(await ToldAsync(Cast.Sami));
        Assert.Equal("Today", Assert.Single(Assert.Single(await MineAsync(Cast.Mona)).Faults).Name);

        long later = await AddSectionAsync(Cast.Mona, "Later");
        RuleForm form = RuleForm.From(Assert.Single(await MineAsync(Cast.Mona)), RuleHolder.OfPerson(Cast.Mona.Id));
        form.Actions = [To(later)];
        await Rules.MakeAsync(Cast.Mona, form);
        Assert.Equal(RuleHealth.Works, Assert.Single(await MineAsync(Cast.Mona)).Health);
    }

    [Fact]
    public async Task A_field_a_rule_asks_for_is_told_to_its_person_only()
    {
        long size = await Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = Cast.ProjectId, Name = "Size", Kind = CustomFieldKind.Text }, Ct);
        long rule = await MakeAsync((Cast.Mona, "Sized", new RuleTriggerForm { Kind = RuleTriggerKind.FieldChanged, FieldId = size }), ToRecent);
        RuleUseQuery query = RuleUseQuery.Of(RuleThing.Field, size).In(Cast.ProjectId);

        RulesAndFormsInUse known = await UsersOfAsync(Cast.Mona, query);
        Assert.Equal([(rule, true, true)], known.Rules.Select(item => (item.Id, item.IsMine, item.HasToStop)));
        RulesAndFormsInUse hidden = await UsersOfAsync(Cast.Sami, query);
        Assert.Empty(hidden.Rules);
        Assert.Equal(0, hidden.HiddenCount);
    }

    private Task<RulesAndFormsInUse> UsersOfAsync(TestWorkspace.Member member, RuleUseQuery query) => Cast.Workspace.Server.Api<IRuleUseService>(member.Browser).FindRulesAndFormsUsingAsync(query, Ct);

    /// <summary>The notices of a Rule that needs fixing the member has once the Rules were looked over.</summary>
    private async Task<IReadOnlyList<InboxItemView>> ToldAsync(TestWorkspace.Member member)
    {
        await Rules.RunAsync();
        return (await Cast.Workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(InboxQueue.Activity, Ct)).Where(item => item.Kind is NoticeKind.RuleSkipsAction or NoticeKind.RuleStopped).ToList();
    }
}
