using Hasana.Server.Client.Reports;

namespace Hasana.Server.Client.Tests;

public sealed class ChartScaleTests
{
    [Theory]
    [InlineData(0, 1, 1, 1)]
    [InlineData(1, 1, 1, 1)]
    [InlineData(4, 0.5, 1, 4)]
    [InlineData(1.6, 0.5, 0.5, 2)]
    [InlineData(12, 1, 5, 15)]
    [InlineData(23, 1, 5, 25)]
    [InlineData(47, 1, 10, 50)]
    [InlineData(230, 1, 50, 250)]
    public void Steps_are_round_and_the_highest_value_fits_under_the_top(double highest, double leastStep, double step, double top)
    {
        ChartScale scale = ChartScale.UpTo(highest, leastStep);

        Assert.Equal((step, top), (Math.Round(scale.Step, 9), Math.Round(scale.Top, 9)));
    }

    [Theory]
    [InlineData(0, 100, 0, 20, 100)]
    [InlineData(4000, 5000, 4000, 200, 5000)]
    [InlineData(-20, 200, -50, 50, 200)]
    [InlineData(999_999_999_999_998, 999_999_999_999_999, 999_999_999_999_000, 1000, 1_000_000_000_000_000)]
    public void A_scale_between_two_values_holds_both_and_need_not_begin_at_0(double lowest, double highest, double bottom, double step, double top)
    {
        ChartScale scale = ChartScale.Between(lowest, highest);

        Assert.Equal((bottom, step, top), (scale.Bottom, scale.Step, scale.Top));
        Assert.InRange(scale.PercentOf(lowest), 0, 100);
        Assert.InRange(scale.PercentOf(highest), 0, 100);
        Assert.Equal(100, scale.PercentOf(top));
    }
}
