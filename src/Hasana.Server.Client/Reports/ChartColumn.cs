using System.Globalization;
using Hasana.Application.Reports;
using Hasana.Domain.Calendar;

namespace Hasana.Server.Client.Reports;

/// <summary>A week or month across a chart: what the axis calls it and what pointing at it tells.</summary>
public sealed record ChartColumn(string AxisText, IReadOnlyList<string> Facts)
{
    private const string MONTH_FORMAT = "MMM";
    private const string MONTH_AND_YEAR_FORMAT = "MMM yyyy";
    private const string DAY_FORMAT = "d MMM";

    /// <summary>The address of the list of what it counts; null for one that opens nothing.</summary>
    public string? Href { get; init; }

    /// <summary>The columns of <paramref name="points" />, each telling the facts <paramref name="readout" /> gives.</summary>
    public static IReadOnlyList<ChartColumn> ListOf(IReadOnlyList<ReportPoint> points, ColumnReadout readout)
    {
        bool isByMonth = points.Any(point => point.Dates.Days > WorkingCalendar.DAYS_IN_WEEK);
        return points.Select(point => new ChartColumn(point.Dates.From.ToString(FormatOf(point), CultureInfo.CurrentCulture), readout.FactsOf(point)) { Href = readout.HrefOf(point) }).ToList();

        string FormatOf(ReportPoint point) => !isByMonth ? DAY_FORMAT : point.Dates.From.Year == points[^1].Dates.To.Year ? MONTH_FORMAT : MONTH_AND_YEAR_FORMAT;
    }
}

/// <summary>What a chart tells of each week or month, and where that opens the list of what it counts, null for nowhere.</summary>
public readonly record struct ColumnReadout(Func<ReportPoint, IReadOnlyList<string>> FactsOf, Func<ReportPoint, string?> HrefOf);
