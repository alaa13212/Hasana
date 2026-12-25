namespace Hasana.Domain.Goals;

/// <summary>The time a goal is for, kept as its first and last day; changing the month a goal year starts moves and renames nothing.</summary>
/// <param name="Number">Which half or quarter of the goal year it is, from 1; 1 for a whole year and 0 for own dates.</param>
public sealed record GoalPeriod(GoalPeriodKind Kind, int Number, DateOnly StartsOn, DateOnly EndsOn)
{
    private const int NO_NUMBER = 0;

    /// <summary>The goal year the period is in, or null for own dates.</summary>
    public GoalYear? Year => Kind == GoalPeriodKind.Custom ? null : new GoalYear(StartsOn.AddMonths(-(Number - 1) * GoalYear.MonthsOf(Kind)));

    /// <summary>Whether the dates are those its kind and number say: whole months of one goal year, or own dates that do not end before they start.</summary>
    public bool IsConsistent => Kind switch
    {
        GoalPeriodKind.Custom => Number == NO_NUMBER && StartsOn <= EndsOn,
        GoalPeriodKind.Year or GoalPeriodKind.Half or GoalPeriodKind.Quarter => Number >= 1 && Number <= GoalYear.MONTHS / GoalYear.MonthsOf(Kind)
                                                                               && StartsOn.Day == 1 && StartsOn.Year > DateOnly.MinValue.Year && StartsOn.Year < DateOnly.MaxValue.Year
                                                                               && Year!.Value.PeriodOf(Kind, Number) == this,
        _ => false,
    };

    /// <summary>The period from <paramref name="startsOn" /> to <paramref name="endsOn" />, both included.</summary>
    public static GoalPeriod Between(DateOnly startsOn, DateOnly endsOn) => new(GoalPeriodKind.Custom, NO_NUMBER, startsOn, endsOn);

    /// <summary>The year, half or quarter with the same dates while goal years start in <paramref name="yearStartMonth" />, else this period.</summary>
    public GoalPeriod NamedInYearsFrom(int yearStartMonth)
    {
        if (StartsOn.Day != 1 || StartsOn.Year == DateOnly.MinValue.Year || EndsOn.Year == DateOnly.MaxValue.Year)
            return this;

        GoalYear year = GoalYear.Of(StartsOn, yearStartMonth);
        return new[] { GoalPeriodKind.Year, GoalPeriodKind.Half, GoalPeriodKind.Quarter }.SelectMany(year.PeriodsOf).FirstOrDefault(period => period.StartsOn == StartsOn && period.EndsOn == EndsOn) ?? this;
    }

    /// <summary>Whether the period can be picked while goal years start in <paramref name="yearStartMonth" />, as own dates always can.</summary>
    public bool FitsYearsFrom(int yearStartMonth) => Year is not { } year || year.StartsOn.Month == yearStartMonth;

    /// <summary>Whether the period is over on <paramref name="today" />.</summary>
    public bool IsPastOn(DateOnly today) => EndsOn < today;
}
