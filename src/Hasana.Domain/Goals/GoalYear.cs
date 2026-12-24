namespace Hasana.Domain.Goals;

/// <summary>The twelve months from <paramref name="StartsOn" />, the first day of a month, which hold a year of Goal periods.</summary>
public readonly record struct GoalYear(DateOnly StartsOn)
{
    /// <summary>The month a goal year starts while the organisation has set none.</summary>
    public const int DEFAULT_START_MONTH = 1;

    public const int MONTHS = 12;

    /// <summary>Whether the year is a calendar year, which is named by one year rather than two.</summary>
    public bool IsCalendarYear => StartsOn.Month == DEFAULT_START_MONTH;

    /// <summary>The goal year <paramref name="day" /> is in, when goal years start in <paramref name="startMonth" />.</summary>
    public static GoalYear Of(DateOnly day, int startMonth) => new(new DateOnly(day.Month < startMonth ? day.Year - 1 : day.Year, startMonth, 1));

    /// <summary>How many months a period of <paramref name="kind" /> lasts.</summary>
    public static int MonthsOf(GoalPeriodKind kind) => kind switch
    {
        GoalPeriodKind.Year => MONTHS,
        GoalPeriodKind.Half => 6,
        GoalPeriodKind.Quarter => 3,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Own dates have no length in months."),
    };

    /// <summary>The goal year <paramref name="years" /> after this one.</summary>
    public GoalYear Plus(int years) => new(StartsOn.AddYears(years));

    /// <summary>The period of <paramref name="kind" /> with <paramref name="number" />, from 1, in this goal year.</summary>
    public GoalPeriod PeriodOf(GoalPeriodKind kind, int number)
    {
        DateOnly startsOn = StartsOn.AddMonths((number - 1) * MonthsOf(kind));
        return new GoalPeriod(kind, number, startsOn, startsOn.AddMonths(MonthsOf(kind)).AddDays(-1));
    }

    /// <summary>Every period of <paramref name="kind" /> in this goal year, in order.</summary>
    public IReadOnlyList<GoalPeriod> PeriodsOf(GoalPeriodKind kind)
    {
        GoalYear year = this;
        return Enumerable.Range(1, MONTHS / MonthsOf(kind)).Select(number => year.PeriodOf(kind, number)).ToList();
    }

    /// <summary>The quarter of this goal year that <paramref name="day" /> is in.</summary>
    public GoalPeriod QuarterOf(DateOnly day) => PeriodsOf(GoalPeriodKind.Quarter).First(quarter => day <= quarter.EndsOn);
}
