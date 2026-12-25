using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Tests;

/// <summary>Which actions of a Rule name all that their kind needs, and nothing else.</summary>
public sealed class RuleEffectTests
{
    private static readonly RuleDay NEXT_DAY = new(1, RuleDayUnit.Days);

    [Fact]
    public void A_field_is_set_to_exactly_one_value()
    {
        RuleEffect set = RuleEffect.Of(RuleActionKind.SetField) with { FieldId = 1 };

        Assert.True((set with { Value = new FieldAnswer(null, 2, null) }).IsComplete);
        Assert.False(set.IsComplete);
        Assert.False((set with { Value = new FieldAnswer("Two", 2, null) }).IsComplete);
        Assert.False((set with { Value = new FieldAnswer(" ", null, null) }).IsComplete);
    }

    [Fact]
    public void A_date_is_never_set_to_where_it_is()
    {
        RuleEffect set = RuleEffect.Of(RuleActionKind.SetDate) with { Date = RuleDate.Due, Day = RuleDay.ON_THE_DATE };

        Assert.True(set.IsComplete);
        Assert.True((set with { CountedFrom = RuleDate.Start }).IsComplete);
        Assert.False((set with { CountedFrom = RuleDate.Due }).IsComplete);
        Assert.True((set with { CountedFrom = RuleDate.Due, Day = NEXT_DAY }).IsComplete);
        Assert.False((set with { Day = null }).IsComplete);
    }

    [Fact]
    public void New_tasks_are_named_counted_and_never_due_in_the_past()
    {
        Assert.True(Adding(new RuleNewTask("Test", 1, null, NEXT_DAY)).IsComplete);
        Assert.False(Adding().IsComplete);
        Assert.False(Adding(new RuleNewTask(" ", null, null, null)).IsComplete);
        Assert.False(Adding(new RuleNewTask("Test", 1, 2, null)).IsComplete);
        Assert.False(Adding(new RuleNewTask("Test", null, null, new RuleDay(-1, RuleDayUnit.Days))).IsComplete);
        Assert.False(Adding(Enumerable.Repeat(new RuleNewTask("Test", null, null, null), RuleNewTasks.MAX_COUNT + 1).ToArray()).IsComplete);
    }

    [Fact]
    public void A_separate_task_needs_a_project_and_is_only_one()
    {
        RuleNewTask task = new("Test", null, null, null);
        RuleEffect make = RuleEffect.Of(RuleActionKind.CreateTask) with { ProjectId = 1, NewTasks = RuleNewTasks.Of([task]) };

        Assert.True(make.IsComplete);
        Assert.False((make with { ProjectId = null }).IsComplete);
        Assert.False((make with { NewTasks = RuleNewTasks.Of([task, task]) }).IsComplete);
        Assert.False((make with { TagId = 1 }).IsComplete);
    }

    [Fact]
    public void An_action_whose_section_was_removed_waits_for_another_choice()
    {
        RuleEffect add = RuleEffect.Of(RuleActionKind.AddToProject) with { ProjectId = 1 };

        Assert.True(add.IsComplete);
        Assert.False((add with { IsSectionGone = true }).IsComplete);
    }

    private static RuleEffect Adding(params RuleNewTask[] tasks) => RuleEffect.Of(RuleActionKind.AddSubtasks) with { NewTasks = RuleNewTasks.Of(tasks) };
}
