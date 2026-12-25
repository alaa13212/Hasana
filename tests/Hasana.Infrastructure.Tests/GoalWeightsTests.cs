using Hasana.Infrastructure.Import;

namespace Hasana.Infrastructure.Tests;

/// <summary>The whole weights the weights Asana gives become.</summary>
public sealed class GoalWeightsTests
{
    [Theory]
    [InlineData("", "")]
    [InlineData("1,1", "1,1")]
    [InlineData("0.5", "1")]
    [InlineData("0.333333,0.666667", "1,2")]
    [InlineData("40,60", "2,3")]
    [InlineData("0.25,0.75,1", "1,3,4")]
    [InlineData("300,100", "3,1")]
    [InlineData("0.001,1", "1,100")]
    [InlineData("1000,999", "1,1")]
    public void Weights_become_the_smallest_whole_numbers_in_the_same_proportions_up_to_100(string asana, string expected) =>
        Assert.Equal(expected, string.Join(',', GoalWeights.ToWhole(asana.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(decimal.Parse).ToList())));
}
