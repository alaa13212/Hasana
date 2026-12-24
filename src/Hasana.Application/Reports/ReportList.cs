namespace Hasana.Application.Reports;

/// <summary>
///     The Reports the Reports page lists beside the caller's own: those of their teams and the teams below ones they lead or dispatch for, of their pinned
///     projects and of the portfolios of those teams and of the teams they are a guest of, by name, then those they opened lately, latest first.
/// </summary>
public sealed record ReportList(IReadOnlyList<ReportLink> Teams, IReadOnlyList<ReportLink> PinnedProjects, IReadOnlyList<ReportLink> Portfolios, IReadOnlyList<ReportLink> Opened)
{
    /// <summary>The most Reports opened lately that are listed.</summary>
    public const int MAX_OPENED = 10;
}
