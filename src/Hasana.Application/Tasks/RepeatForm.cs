using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What setting, changing or stopping a task's Repeat asks.</summary>
public sealed class RepeatForm
{
    public long TaskId { get; set; }

    /// <summary>How the next copy is dated; null stops the Repeat.</summary>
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

    /// <summary>The pattern the answers describe; null when they stop the Repeat.</summary>
    public RepeatPattern? Pattern => Kind is { } kind ? new RepeatPattern(kind, Unit, Interval, Weekdays) : null;
}
