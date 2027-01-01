using System.Globalization;
using System.Text.Json.Serialization;
using Hasana.Domain.Calendar;

namespace Hasana.Application.Filtering;

/// <summary>The day, period or span of days a date condition names.</summary>
public sealed class FilterDate
{
    /// <summary>The most days a condition counts back or ahead.</summary>
    public const int MAX_COUNT = 36_500;

    /// <summary>How many days a new span of days from today takes in.</summary>
    private const int FIRST_SPAN = 14;

    public RelativeDay Kind { get; set; } = RelativeDay.Today;

    /// <summary>How many days back or ahead, where <see cref="IsCounted" /> holds.</summary>
    public int Count { get; set; }

    /// <summary>The date written out, for <see cref="RelativeDay.On" />.</summary>
    public DateOnly? On { get; set; }

    /// <summary>The first day of a <see cref="RelativeDay.Between" /> span; null for one open at its start.</summary>
    public DateOnly? From { get; set; }

    /// <summary>The last day of a <see cref="RelativeDay.Between" /> span; null for one open at its end.</summary>
    public DateOnly? To { get; set; }

    /// <summary>Whether the day or span is a number of days from today.</summary>
    [JsonIgnore]
    public bool IsCounted => Kind is RelativeDay.DaysAgo or RelativeDay.DaysAhead or RelativeDay.NextDays or RelativeDay.LastDays;

    /// <summary>Whether a written date is asked for and none is there.</summary>
    [JsonIgnore]
    public bool IsUnwritten => this is { Kind: RelativeDay.On, On: null } or { Kind: RelativeDay.Between, From: null, To: null };

    /// <summary>Whether a span ends before it starts.</summary>
    [JsonIgnore]
    public bool IsBackwards => Kind == RelativeDay.Between && From > To;

    /// <summary>A new date of <paramref name="kind" />, without a written day.</summary>
    public static FilterDate Of(RelativeDay kind) => new() { Kind = kind, Count = kind is RelativeDay.NextDays or RelativeDay.LastDays ? FIRST_SPAN : 0 };

    /// <summary>A date of <paramref name="kind" /> with the number of days <paramref name="typed" />, 0 for what is no number.</summary>
    public static FilterDate Counted(RelativeDay kind, string typed) =>
        new() { Kind = kind, Count = int.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out int count) ? Math.Min(count, MAX_COUNT) : 0 };

    /// <summary>Whether <paramref name="other" /> names the same day, period or span.</summary>
    public bool IsSameAs(FilterDate other) => (Kind, Count, On, From, To) == (other.Kind, other.Count, other.On, other.From, other.To);

    /// <summary>
    ///     The first and last day of the period on <paramref name="calendar" />, <see cref="DateOnly.MinValue" /> and <see cref="DateOnly.MaxValue" /> for an open end; null while
    ///     no date is written.
    /// </summary>
    public (DateOnly From, DateOnly To)? RangeIn(WorkingCalendar calendar)
    {
        DateOnly today = calendar.Today;
        int count = Math.Clamp(Count, 0, MAX_COUNT);
        return Kind switch
        {
            RelativeDay.On => On is { } day ? (day, day) : null,
            RelativeDay.Today => (today, today),
            RelativeDay.Yesterday => (today.AddDays(-1), today.AddDays(-1)),
            RelativeDay.Tomorrow => (today.AddDays(1), today.AddDays(1)),
            RelativeDay.DaysAgo => (today.AddDays(-count), today.AddDays(-count)),
            RelativeDay.DaysAhead => (today.AddDays(count), today.AddDays(count)),
            RelativeDay.NextDays => (today, today.AddDays(count)),
            RelativeDay.LastDays => (today.AddDays(-count), today),
            RelativeDay.Between => IsUnwritten ? null : (From ?? DateOnly.MinValue, To ?? DateOnly.MaxValue),
            RelativeDay.ThisWeek => WeekFrom(calendar.StartOfWeek(today)),
            RelativeDay.LastWeek => WeekFrom(calendar.StartOfWeek(today).AddDays(-WorkingCalendar.DAYS_IN_WEEK)),
            RelativeDay.NextWeek => WeekFrom(calendar.StartOfWeek(today).AddDays(WorkingCalendar.DAYS_IN_WEEK)),
            RelativeDay.ThisMonth => MonthOf(today),
            RelativeDay.LastMonth => MonthOf(today.AddMonths(-1)),
            RelativeDay.NextMonth => MonthOf(today.AddMonths(1)),
            _ => null,
        };
    }

    private static (DateOnly, DateOnly) WeekFrom(DateOnly first) => (first, WorkingCalendar.EndOfWeek(first));

    private static (DateOnly, DateOnly) MonthOf(DateOnly day)
    {
        DateOnly first = new(day.Year, day.Month, 1);
        return (first, first.AddMonths(1).AddDays(-1));
    }
}
