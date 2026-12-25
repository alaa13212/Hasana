using Hasana.Domain.Goals;

namespace Hasana.Infrastructure.Import;

/// <summary>Turns the weights Asana gives what is connected to a goal into Hasana's.</summary>
internal static class GoalWeights
{
    /// <summary>How far from a whole number a weight may be and still count as one.</summary>
    private const decimal TOLERANCE = 0.01m;

    /// <summary>The smallest whole weights in the proportions of <paramref name="weights" />, all above 0; the nearest ones Hasana takes when it takes none in those proportions.</summary>
    public static IReadOnlyList<int> ToWhole(IReadOnlyCollection<decimal> weights)
    {
        if (weights.Count == 0)
            return [];

        decimal largest = weights.Max();
        IEnumerable<decimal[]> scaled = Enumerable.Range(1, GoalConnection.MAX_WEIGHT).Select(top => weights.Select(weight => weight / largest * top).ToArray());
        decimal[] chosen = scaled.FirstOrDefault(tried => tried.All(IsWhole)) ?? weights.Select(weight => weight / largest * GoalConnection.MAX_WEIGHT).ToArray();
        return chosen.Select(weight => Math.Max(GoalConnection.DEFAULT_WEIGHT, (int)decimal.Round(weight, MidpointRounding.AwayFromZero))).ToList();
    }

    private static bool IsWhole(decimal weight) => decimal.Round(weight) >= 1 && Math.Abs(weight - decimal.Round(weight)) <= TOLERANCE;
}
