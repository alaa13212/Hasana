using Hasana.Domain.Calendar;

namespace Hasana.Domain.Rules;

/// <summary>A day a <see cref="Rule" /> starts on or gives a task, counted from another day.</summary>
/// <param name="Offset">How many days after that day; below zero before it, and zero on it.</param>
/// <param name="Unit">What is counted; <see cref="RuleDayUnit.Days" /> on the date itself.</param>
public readonly record struct RuleDay(int Offset, RuleDayUnit Unit)
{
    /// <summary>The most days from the date.</summary>
    public const int MAX_COUNT = 365;

    /// <summary>The date itself.</summary>
    public static readonly RuleDay ON_THE_DATE = new(0, RuleDayUnit.Days);

    /// <summary>Whether the count is within <see cref="MAX_COUNT" /> and the date itself is counted in days.</summary>
    public bool IsValid => Math.Abs((long)Offset) <= MAX_COUNT && Enum.IsDefined(Unit) && (Offset != 0 || Unit == RuleDayUnit.Days);

    /// <summary>The day counted from <paramref name="date" /> in <paramref name="calendar" />.</summary>
    public DateOnly From(DateOnly date, WorkingCalendar calendar)
    {
        if (Unit == RuleDayUnit.Days)
            return date.AddDays(Offset);

        return Offset < 0 ? calendar.SubtractWorkingDays(date, -Offset) : calendar.AddWorkingDays(date, Offset);
    }

    /// <summary>The dates whose day, as <see cref="From" /> counts it, is one of <paramref name="days" />.</summary>
    public DaySpan DatesReaching(DaySpan days, WorkingCalendar calendar)
    {
        if (Unit == RuleDayUnit.Days)
            return new DaySpan(days.First.AddDays(-Offset), days.Last.AddDays(-Offset));

        return Offset < 0
            ? new DaySpan(calendar.AddWorkingDays(days.First.AddDays(-1), -Offset).AddDays(1), calendar.AddWorkingDays(days.Last, -Offset))
            : new DaySpan(calendar.SubtractWorkingDays(days.First, Offset), calendar.SubtractWorkingDays(days.Last.AddDays(1), Offset).AddDays(-1));
    }
}
