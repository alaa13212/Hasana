using Hasana.Application.Reports;

namespace Hasana.Infrastructure.Reports;

/// <summary>A row that an item, a task or an ask, belongs in: its name, null for a row its key names, and whether the caller may read it there.</summary>
internal readonly record struct FoundRow(long ItemId, ReportRowKey Key, string? Name, bool IsReadable)
{
    /// <summary>The row of the team, project or Tag <paramref name="finding" /> tells.</summary>
    public static FoundRow From(NamedFinding finding) => new(finding.ItemId, ReportRowKey.Of(finding.Id), finding.Name, finding.IsReadable);

    /// <summary>The row of every option called as the one <paramref name="finding" /> tells.</summary>
    public static FoundRow FromOption(NamedFinding finding) => new(finding.ItemId, ReportRowKey.Of(finding.Name), finding.Name, finding.IsReadable);

    /// <summary>The row of the Review type and Deliverable kind <paramref name="finding" /> tells.</summary>
    public static FoundRow From(ReviewFinding finding) =>
        new(finding.ItemId, ReportRowKey.Of(new ReviewTypeAndKind(finding.Kind, finding.TypeName ?? string.Empty, finding.KindName ?? string.Empty, finding.Carries)), null, true);
}
