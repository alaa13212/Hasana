using Hasana.Domain.Goals;
using Hasana.Domain.Projects;

namespace Hasana.Domain.Tests;

public sealed class GoalMeasureTests
{
    [Theory]
    [InlineData(0, 100, 40, 40)]
    [InlineData(20, 80, 50, 50)]
    [InlineData(0, 50, 60, 120)]
    [InlineData(200, 50, 200, 0)]
    [InlineData(200, 50, 125, 50)]
    [InlineData(200, 50, 20, 120)]
    [InlineData(200, 50, 230, -20)]
    [InlineData(0, 1000, 999, 99)]
    [InlineData(0, 3, 1, 33)]
    [InlineData(-10, 10, 0, 50)]
    public void Progress_runs_from_the_starting_value_to_the_target_also_downwards_and_past_it(int start, int target, int value, int percent) =>
        Assert.Equal(percent, new GoalMeasure(GoalMeasureKind.Number, "SAR", start, target).PercentAt(value));

    [Theory]
    [InlineData(GoalMeasureKind.Number, "sar", true)]
    [InlineData(GoalMeasureKind.Number, "SAR", true)]
    [InlineData(GoalMeasureKind.Number, "USD", false)]
    [InlineData(GoalMeasureKind.SubgoalSum, "SAR", false)]
    public void Values_count_on_in_the_same_way_and_unit_however_it_is_capitalised(GoalMeasureKind kind, string unit, bool isSame) =>
        Assert.Equal(isSame, new GoalMeasure(kind, unit, 10, 50).CountsAs(new GoalMeasure(GoalMeasureKind.Number, "SAR", 0, 100)));

    [Fact]
    public void The_furthest_numbers_a_goal_takes_still_have_a_progress() =>
        Assert.Equal(1_999_999_999_999_998m * 10_000 * 100,
            new GoalMeasure(GoalMeasureKind.Number, "SAR", -GoalMeasure.MAX_NUMBER, -GoalMeasure.MAX_NUMBER + 0.0001m).PercentAt(GoalMeasure.MAX_NUMBER));

    [Fact]
    public void An_average_weighs_each_sub_goal_between_nothing_and_all_of_it_and_leaves_out_what_does_not_count()
    {
        GoalMeasure average = GoalMeasure.AverageOf(GoalMeasureKind.SubgoalAverage);
        GoalMeasure hours = new(GoalMeasureKind.Number, "hours", 0, 50);

        Assert.Equal(62.5m, average.CurrentOf(
        [
            (GoalContribution.Of(average, new SubgoalStanding(hours, 60, null)), 1),
            (GoalContribution.Of(average, new SubgoalStanding(hours, 25, GoalStatus.Missed)), 3),
            (GoalContribution.Of(average, new SubgoalStanding(hours, 0, GoalStatus.Dropped)), 100),
            (GoalContribution.Of(average, new SubgoalStanding(GoalMeasure.NONE, null, null)), 100),
        ]));
        Assert.Null(average.CurrentOf([(GoalContribution.Of(average, new SubgoalStanding(average, null, null)), 1)]));
    }

    [Fact]
    public void A_sum_adds_the_real_values_of_its_unit_whatever_their_weight()
    {
        GoalMeasure sum = new(GoalMeasureKind.SubgoalSum, "SAR", 0, 100);

        Assert.Equal(130, sum.CurrentOf(
        [
            (GoalContribution.Of(sum, new SubgoalStanding(new GoalMeasure(GoalMeasureKind.Number, "sar", 0, 50), 150, null)), 9),
            (GoalContribution.Of(sum, new SubgoalStanding(new GoalMeasure(GoalMeasureKind.Number, "SAR", 0, 50), -20, null)), 1),
            (GoalContribution.Of(sum, new SubgoalStanding(new GoalMeasure(GoalMeasureKind.Number, "hours", 0, 50), 7, null)), 1),
        ]));
    }

    [Theory]
    [InlineData(4, 1, null, GoalItemCounting.Counted, 25)]
    [InlineData(4, 1, StatusUpdateValue.Complete, GoalItemCounting.Counted, 25)]
    [InlineData(4, 1, StatusUpdateValue.Dropped, GoalItemCounting.Dropped, 0)]
    [InlineData(0, 0, null, GoalItemCounting.NoMilestones, 0)]
    public void A_project_counts_as_its_milestones_stand_unless_it_has_none_or_was_dropped(int count, int reached, StatusUpdateValue? reported, GoalItemCounting counting, int percent) =>
        Assert.Equal(new GoalContribution(counting, percent), GoalContribution.Of(GoalMeasure.AverageOf(GoalMeasureKind.Milestones), new ProjectMilestoneStanding(count, reached, reported)));
}
