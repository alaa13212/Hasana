namespace Hasana.Domain.WizardRounds;

/// <summary>The numbers a question takes: from the lowest to the highest, a step apart.</summary>
public sealed record WizardRange(decimal Min, decimal Max, decimal Step, string? Unit)
{
    private const decimal MAX_NUMBER = 1_000_000_000_000_000;

    /// <summary>Whether the numbers from <paramref name="min" /> to <paramref name="max" /> are small enough to count with.</summary>
    public static bool CanCount(decimal min, decimal max) => min >= -MAX_NUMBER && max <= MAX_NUMBER;

    /// <summary>Whether <paramref name="number" /> is one of them.</summary>
    public bool Takes(decimal number) => number >= Min && number <= Max && (number - Min) % Step == 0;

    /// <summary>The one of them nearest to <paramref name="number" />, which lies between the lowest and the highest.</summary>
    public decimal NearestTo(decimal number)
    {
        decimal below = number - (number - Min) % Step;
        return number - below < Step / 2 || below + Step > Max ? below : below + Step;
    }
}
