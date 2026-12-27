using System.Collections.Immutable;
using Hasana.Application.Reports;
using Hasana.Domain.Reports;

namespace Hasana.Server.Client.Reports;

/// <summary>The main figures read so far of the Reports a page lists.</summary>
/// <param name="Mine">Those of the reader's own Report; null until they are read.</param>
/// <param name="Listed">Those of the others.</param>
public sealed record ReportGlances(ReportGlance? Mine, ImmutableDictionary<ReportSubject, ReportGlance> Listed)
{
    /// <summary>None read yet.</summary>
    public static readonly ReportGlances NONE = new(null, ImmutableDictionary<ReportSubject, ReportGlance>.Empty);

    /// <summary>The figures of the Report of <paramref name="subject" />; null until they are read.</summary>
    public ReportGlance? Of(ReportSubject subject) => Listed.GetValueOrDefault(subject);

    /// <summary>With <paramref name="glance" /> as the figures of the Report of <paramref name="subject" />.</summary>
    public ReportGlances With(ReportSubject subject, ReportGlance glance) => this with { Listed = Listed.SetItem(subject, glance) };
}
