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
}
