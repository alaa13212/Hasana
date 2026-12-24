using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What choosing how a task repeats asks.</summary>
public class RepeatPatternForm
{
    /// <summary>How the next copy is dated; null for no Repeat.</summary>
    [DefinedValue(Refusal.UnknownRepeatKind)]
    public RepeatKind? Kind { get; set; } = RepeatKind.Weekly;

    /// <summary>What a custom Repeat counts its interval in.</summary>
    [DefinedValue(Refusal.UnknownRepeatKind)]
    public RepeatUnit Unit { get; set; } = RepeatUnit.Day;

    /// <summary>How many days, weeks, months or years pass between copies.</summary>
    [PositiveNumber(Refusal.InvalidRepeatInterval, Max = RepeatPattern.MAX_INTERVAL)]
    public int Interval { get; set; } = 1;

    /// <summary>The weekdays a weekly Repeat falls on.</summary>
    [NotEmpty(Refusal.RepeatNeedsWeekdays, When = nameof(ShouldHaveWeekdays))]
    public IReadOnlyList<DayOfWeek> Weekdays { get; set; } = [];

    /// <summary>Whether the answers describe a pattern that needs weekdays.</summary>
    public bool ShouldHaveWeekdays => Pattern is { ShouldHaveWeekdays: true };

    /// <summary>Whether the answers describe a pattern that counts an interval.</summary>
    public bool HasInterval => Pattern is { HasInterval: true };

    /// <summary>The pattern the answers describe; null for no Repeat.</summary>
    public RepeatPattern? Pattern => Kind is { } kind ? new RepeatPattern(kind, Unit, Interval, Weekdays) : null;

    /// <summary>The answers that describe <paramref name="pattern" />, null for no Repeat.</summary>
    public static RepeatPatternForm Of(RepeatPattern? pattern) => pattern is { } chosen
        ? new RepeatPatternForm { Kind = chosen.Kind, Unit = chosen.Unit, Interval = chosen.Interval, Weekdays = chosen.Weekdays }
        : new RepeatPatternForm { Kind = null };
}
