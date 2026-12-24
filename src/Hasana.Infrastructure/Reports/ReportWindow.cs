using Hasana.Application.Reports;
using Hasana.Domain.Calendar;

namespace Hasana.Infrastructure.Reports;

/// <summary>The days a Report counts and the period before them, as moments in the organisation's calendar.</summary>
internal sealed record ReportWindow(ReportDates Dates, WorkingCalendar Calendar)
{
    /// <summary>When the period before begins.</summary>
    public DateTimeOffset StartBefore => Calendar.StartOf(Dates.Before().From);

    /// <summary>When the period begins.</summary>
    public DateTimeOffset Start { get; } = Calendar.StartOf(Dates.From);

    /// <summary>When the period has ended.</summary>
    public DateTimeOffset End { get; } = Calendar.StartOf(Dates.To.AddDays(1));

    /// <summary>The moment the asks of the period still waiting are counted at.</summary>
    public ReportMoment Moment => new(Calendar.Now, Calendar);

    /// <summary>The moment the asks of the period before still waiting are counted at: as long ago as that period lies back.</summary>
    public ReportMoment MomentBefore => new(Calendar.Now.AddDays(-Dates.Days), Calendar);

    /// <summary>The weeks or months the charts show, each as the days they count.</summary>
    public IEnumerable<ReportWindow> Parts() => Dates.Split(Calendar).Select(dates => new ReportWindow(dates, Calendar));

    /// <summary>Whether <paramref name="moment" /> falls in the period.</summary>
    public bool Holds(DateTimeOffset moment) => moment >= Start && moment < End;
}
