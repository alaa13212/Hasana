using Hasana.Application.Reports;
using Hasana.Domain.Calendar;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Reports;

/// <summary>A chart of a Report's weeks or months.</summary>
public abstract class ReportChartBase : ComponentBase
{
    /// <summary>The weeks or months shown, first to last.</summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<ReportPoint> Points { get; set; } = [];

    /// <summary>What every number here shares, such as whose Report it is of.</summary>
    [Parameter, EditorRequired]
    public ReportCondition Counted { get; set; } = null!;

    /// <summary>The organisation's working calendar; null while it is read, which leaves dates whole.</summary>
    [CascadingParameter]
    protected WorkingCalendar? Calendar { get; set; }

    /// <summary>What every number of <paramref name="point" /> shares.</summary>
    protected ReportCondition CountedIn(ReportPoint point) => Counted with { Dates = point.Dates, Within = Counted.Dates };
}
