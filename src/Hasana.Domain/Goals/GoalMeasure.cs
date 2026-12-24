using System.ComponentModel.DataAnnotations;

namespace Hasana.Domain.Goals;

/// <summary>How a goal is measured: the way, and the numbers its progress runs between.</summary>
/// <param name="Unit">What a number counts, as typed; empty for any other way.</param>
/// <param name="Target">The number aimed for, which may be below <paramref name="Start" />.</param>
public sealed record GoalMeasure(GoalMeasureKind Kind, [property: StringLength(GoalMeasure.MAX_UNIT_LENGTH)] string Unit, decimal Start, decimal Target)
{
    public const int MAX_UNIT_LENGTH = 30;

    /// <summary>The largest number a goal takes; the smallest is as far below 0.</summary>
    public const decimal MAX_NUMBER = 999_999_999_999_999m;

    /// <summary>The most decimals a number of a goal has.</summary>
    public const int MAX_DECIMALS = 4;

    private const int WHOLE = 100;

    /// <summary>The measure of a goal that has none.</summary>
    public static readonly GoalMeasure NONE = new(GoalMeasureKind.None, string.Empty, 0, 0);

    /// <summary>Whether the goal is measured at all.</summary>
    public bool IsMeasured => Kind != GoalMeasureKind.None;

    /// <summary>Whether a goal takes <paramref name="number" /> as its starting value, target or value.</summary>
    public static bool Accepts(decimal number) => Math.Abs(number) <= MAX_NUMBER && decimal.Round(number, MAX_DECIMALS) == number;

    /// <summary>Whether values of <paramref name="other" /> mean the same in this measure: the way and the unit are one.</summary>
    public bool CountsAs(GoalMeasure other) => (Kind, Unit) == (other.Kind, other.Unit);

    /// <summary><paramref name="number" /> in this measure.</summary>
    public GoalAmount AmountOf(decimal number) => new(Kind, Unit, number);

    /// <summary>How far <paramref name="value" /> is from the starting value to the target in whole percent, a begun one left out: below 0 before the start and over 100 past the target.</summary>
    public decimal PercentAt(decimal value) => decimal.Floor((value - Start) * WHOLE / (Target - Start));
}
