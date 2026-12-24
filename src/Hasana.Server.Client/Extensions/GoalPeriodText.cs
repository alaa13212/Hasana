using System.Globalization;
using Hasana.Domain.Goals;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The words that name a Goal period.</summary>
public static class GoalPeriodText
{
    private const string MONTH_FORMAT = "MMMM";
    private const string MONTH_AND_YEAR_FORMAT = "MMMM yyyy";

    /// <summary>The name of <paramref name="period" />, such as "2027", "H1 2027" or "Q1 2026/27", or its first and last day, as read on <paramref name="today" />, for own dates.</summary>
    public static string PeriodName(this IStringLocalizer<Strings> localizer, GoalPeriod period, DateOnly today) => period switch
    {
        { Year: not { } } => WrittenRange.From(new DateRange(period.StartsOn, period.EndsOn), today).Text,
        { Kind: GoalPeriodKind.Year, Year: { } year } => localizer.YearName(year),
        { Year: { } year } => localizer[$"{nameof(GoalPeriod)}{period.Kind}{period.Number}", localizer.YearName(year)],
    };

    /// <summary>The months <paramref name="period" /> runs from and to, such as "January – March 2027"; null for own dates.</summary>
    public static string? Months(this GoalPeriod period)
    {
        if (period.Kind == GoalPeriodKind.Custom)
            return null;

        string firstFormat = period.StartsOn.Year == period.EndsOn.Year ? MONTH_FORMAT : MONTH_AND_YEAR_FORMAT;
        return period.StartsOn.ToString(firstFormat, CultureInfo.CurrentCulture) + WrittenRange.MARK + period.EndsOn.ToMonthAndYear();
    }

    /// <summary>The year, or both years, <paramref name="year" /> is named by, such as "2027" or "2026/27".</summary>
    private static LocalizedString YearName(this IStringLocalizer<Strings> localizer, GoalYear year) =>
        year.IsCalendarYear ? localizer["GoalYearName", year.StartsOn] : localizer["GoalYearSpan", year.StartsOn, year.Plus(1).StartsOn];
}
