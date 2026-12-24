using Hasana.Domain.Goals;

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

    [Fact]
    public void The_furthest_numbers_a_goal_takes_still_have_a_progress() =>
        Assert.Equal(1_999_999_999_999_998m * 10_000 * 100,
            new GoalMeasure(GoalMeasureKind.Number, "SAR", -GoalMeasure.MAX_NUMBER, -GoalMeasure.MAX_NUMBER + 0.0001m).PercentAt(GoalMeasure.MAX_NUMBER));
}
