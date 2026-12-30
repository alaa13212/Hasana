using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>What a Rule does, and says of itself, while something one of its Branches names is gone.</summary>
public sealed class RuleBranchFixingTests(PostgresContainer postgres) : RuleFixingTestsBase(postgres)
{
    [Fact]
    public async Task A_thing_gone_from_the_conditions_of_any_branch_stops_the_whole_rule_and_marks_that_branch()
    {
        long doing = await Rules.AddSectionAsync("Doing");
        RuleForm form = FormOf(("Sort", RuleCast.Added), RuleCast.Set(WorkStatus.InProgress));
        form.Branches = [BranchCast.Named("Red", RuleCast.Say("Red")), BranchCast.Otherwise().With(BranchCast.When(In(doing)))];
        long rule = await Rules.MakeAsync(Cast.Mona, form);
        Assert.Equal([(rule, true)], await StoppingAsync(Cast.Mona, RuleUseQuery.Of(RuleThing.Section, doing).In(Cast.ProjectId)));
        await RemoveSectionAsync(doing);

        long task = await AddAsync("Red");

        Assert.Equal((WorkStatus.ToDo, null), await Rules.OutcomeAsync(task));
        RuleView read = await ReadAsync(rule);
        RuleFault fault = Assert.Single(read.Faults);
        Assert.Equal((RuleHealth.Stops, RulePart.OfBranch(3).About(RuleThing.Section, doing), "Doing"), (read.Health, fault.Part, fault.Name));
        Assert.True(read.Branches[1].Branches[0].Conditions!.Conditions[0].IsUnavailable);
        Assert.Empty((await Rules.Of(Cast.Mona).GetRunsAsync(new RuleRunsQuery { RuleId = rule }, Ct)).Runs);
    }

    [Fact]
    public async Task A_thing_gone_from_an_action_of_a_branch_skips_only_that_action_and_marks_it_by_its_place_in_the_rule()
    {
        long doing = await Rules.AddSectionAsync("Doing");
        RuleForm form = FormOf(("Sort", RuleCast.Added), RuleCast.Say("Start"));
        form.Branches = [BranchCast.Named("Red", RuleCast.MoveTo(doing), RuleCast.Set(WorkStatus.InProgress)), BranchCast.Otherwise(RuleCast.Set(WorkStatus.Done))];
        long rule = await Rules.MakeAsync(Cast.Mona, form);
        Assert.Equal([(rule, false)], await StoppingAsync(Cast.Mona, RuleUseQuery.Of(RuleThing.Section, doing).In(Cast.ProjectId)));
        await RemoveSectionAsync(doing);

        long red = await AddAsync("Red");

        Assert.Equal((WorkStatus.InProgress, null), await Rules.OutcomeAsync(red));
        Assert.Equal([null, Refusal.UnknownSection, null], await Rules.SkippedAsync(rule));
        RuleView read = await ReadAsync(rule);
        Assert.Equal((RuleHealth.SkipsActions, RulePart.Of(RuleStepKind.Action, 2).About(RuleThing.Section, doing)), (read.Health, Assert.Single(read.Faults).Part));
    }

    [Fact]
    public async Task A_rule_whose_branch_is_mended_runs_again()
    {
        long doing = await Rules.AddSectionAsync("Doing");
        RuleForm form = FormOf(("Sort", RuleCast.Added));
        form.Branches = [BranchCast.When(In(doing), RuleCast.Say("There")), BranchCast.Otherwise(RuleCast.Set(WorkStatus.Done))];
        long rule = await Rules.MakeAsync(Cast.Mona, form);
        await RemoveSectionAsync(doing);

        RuleForm renamed = RuleForm.From(await ReadAsync(rule), RuleHolder.OfProject(Cast.ProjectId));
        renamed.Name = "Sort out";
        await Rules.MakeAsync(Cast.Mona, renamed);
        Assert.Equal(RuleHealth.Stops, (await ReadAsync(rule)).Health);

        RuleForm mended = RuleForm.From(await ReadAsync(rule), RuleHolder.OfProject(Cast.ProjectId));
        mended.Branches.RemoveAt(0);
        mended.Branches.Insert(0, BranchCast.Named("Red"));
        await Rules.MakeAsync(Cast.Mona, mended);

        Assert.Equal(RuleHealth.Works, (await ReadAsync(rule)).Health);
        Assert.Equal((WorkStatus.Done, null), await Rules.OutcomeAsync(await AddAsync("Sketch")));
    }

    [Fact]
    public async Task A_condition_that_lost_its_field_is_marked_although_another_field_took_the_name()
    {
        await Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = Cast.ProjectId, Name = "Notes", Kind = CustomFieldKind.Text }, Ct);
        FilterCondition asks = new() { Field = FilterField.CustomField, CustomName = "Notes", CustomKind = CustomFieldKind.Text, Operator = FilterOperator.IsEmpty };
        RuleForm form = FormOf(("Sort", RuleCast.Added));
        form.Branches = [BranchCast.When(asks, RuleCast.Say("Empty"))];
        long rule = await Rules.MakeAsync(Cast.Mona, form);
        Assert.False(Assert.Single((await ReadAsync(rule)).Branches[0].Conditions!.Conditions).IsUnavailable);

        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
        {
            Rule stored = await db.Rules.SingleAsync(item => item.Id == rule, Ct);
            stored.Branches = RuleBranches.Of([stored.Branches!.All[0] with { ConditionsText = FilterAddress.Write(BranchCast.Only(asks)) }]);
            await db.SaveChangesAsync(Ct);
        }

        RuleView read = await ReadAsync(rule);
        Assert.Equal(RuleHealth.Stops, read.Health);
        Assert.True(Assert.Single(read.Branches[0].Conditions!.Conditions).IsUnavailable);
    }

    private static FilterCondition In(long sectionId) => new() { Field = FilterField.Section, Operator = FilterOperator.Is, Values = [$"{sectionId}"] };
}
