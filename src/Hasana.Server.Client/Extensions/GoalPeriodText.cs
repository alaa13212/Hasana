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

    /// <summary>The name of <paramref name="period" />, such as "2027", "H1 2027" or "Q1 2026/27", or its first and last day for own dates.</summary>
    public static string PeriodName(this IStringLocalizer<Strings> localizer, GoalPeriod period) => period switch
    {
        { Year: not { } } => new DateRange(period.StartsOn, period.EndsOn).ToShortDates(),
        { Kind: GoalPeriodKind.Year, Year: { } year } => localizer.YearName(year),
        { Year: { } year } => localizer[$"{nameof(GoalPeriod)}{period.Kind}{period.Number}", localizer.YearName(year)],
    };

    /// <summary>The months <paramref name="period" /> runs from and to, such as "January – March 2027"; null for own dates, whose name already tells when they are.</summary>
    public static string? Months(this GoalPeriod period) => period.Kind == GoalPeriodKind.Custom
        ? null
        : new DateRange(period.StartsOn, period.EndsOn).Join(day =>
            day.ToString(day == period.StartsOn && period.StartsOn.Year == period.EndsOn.Year ? MONTH_FORMAT : MONTH_AND_YEAR_FORMAT, CultureInfo.CurrentCulture));

    /// <summary>The year, or both years, <paramref name="year" /> is named by, such as "2027" or "2026/27".</summary>
    private static LocalizedString YearName(this IStringLocalizer<Strings> localizer, GoalYear year) =>
        year.IsCalendarYear ? localizer["GoalYearName", year.StartsOn] : localizer["GoalYearSpan", year.StartsOn, year.Plus(1).StartsOn];
}
