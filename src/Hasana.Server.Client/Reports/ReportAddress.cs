using Hasana.Application.Reports;
using Hasana.Domain.Extensions;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Reports;

/// <summary>How a page's address writes the period its Report counts and how its table is grouped.</summary>
public static class ReportAddress
{
    /// <summary>The query name that picks the period; the one a Report starts on has none.</summary>
    public const string PERIOD_QUERY = "period";

    /// <summary>The query name that holds the first of the reader's own dates.</summary>
    public const string FROM_QUERY = "from";

    /// <summary>The query name that holds the last of the reader's own dates.</summary>
    public const string TO_QUERY = "to";

    /// <summary>The query name that picks how the table is grouped; the grouping a Report starts with has none.</summary>
    public const string GROUP_QUERY = "group";

    private const string FIELD_PREFIX = "field:";

    /// <summary>The periods a reader picks from.</summary>
    public static readonly IReadOnlyList<ReportPeriod> PERIODS =
        [ReportPeriod.FourWeeks, ReportPeriod.ThreeMonths, ReportPeriod.SixMonths, ReportPeriod.TwelveMonths, ReportPeriod.OwnDates];

    /// <summary>The name each period but the one a Report starts on has in the address.</summary>
    private static readonly IReadOnlyDictionary<ReportPeriod, string> NAMES = new Dictionary<ReportPeriod, string>
    {
        [ReportPeriod.FourWeeks] = "4w",
        [ReportPeriod.SixMonths] = "6m",
        [ReportPeriod.TwelveMonths] = "12m",
        [ReportPeriod.OwnDates] = "own",
    };

    /// <summary>The name each grouping but those by a Custom field has in the address.</summary>
    private static readonly IReadOnlyDictionary<ReportGrouping, string> GROUPING_NAMES = new Dictionary<ReportGrouping, string>
    {
        [ReportGrouping.Team] = "team",
        [ReportGrouping.Project] = "project",
        [ReportGrouping.ReviewType] = "review",
        [ReportGrouping.Tag] = "tag",
    };

    /// <summary>The grouping that <paramref name="text" /> names; null for none or an unknown one.</summary>
    public static ReportGroupBy? ReadGrouping(string? text)
    {
        if (text?.StartsWith(FIELD_PREFIX, StringComparison.Ordinal) == true)
            return new ReportGroupBy(ReportGrouping.Field, text[FIELD_PREFIX.Length..]) is { IsValid: true } byField ? byField : null;

        return GROUPING_NAMES.Where(named => named.Value == text).Select(named => (ReportGroupBy?)new ReportGroupBy(named.Key)).FirstOrDefault();
    }

    /// <summary>What the address holds for <paramref name="by" />.</summary>
    public static string WriteGrouping(ReportGroupBy by) => by.Grouping == ReportGrouping.Field ? FIELD_PREFIX + by.FieldName : GROUPING_NAMES[by.Grouping];

    /// <summary>The period that <paramref name="text" /> names: three months for none or an unknown one.</summary>
    public static ReportPeriod ReadPeriod(string? text) => PERIODS.FirstOrDefault(period => text is not null && NAMES.GetValueOrDefault(period) == text, ReportPeriod.ThreeMonths);

    /// <summary>The day that <paramref name="text" /> writes; null for none or no date.</summary>
    public static DateOnly? ReadDay(string? text) => text.TryParseIsoDate(out DateOnly day) ? day : null;

    /// <summary>The address of the Report at <paramref name="path" /> opened on <paramref name="period" />.</summary>
    public static string On(string path, ReportPeriod period) => NAMES.TryGetValue(period, out string? name) ? $"{path}{(path.Contains('?', StringComparison.Ordinal) ? '&' : '?')}{PERIOD_QUERY}={name}" : path;

    /// <summary>What the address holds for <paramref name="period" /> with the reader's own <paramref name="dates" />.</summary>
    public static Dictionary<string, object?> Write(ReportPeriod period, DateRange dates) => new()
    {
        [PERIOD_QUERY] = NAMES.GetValueOrDefault(period),
        [FROM_QUERY] = dates.Start.ToIsoDate(),
        [TO_QUERY] = dates.End.ToIsoDate(),
    };
}
