using Hasana.Domain.Import;

namespace Hasana.Application.Import;

/// <summary>
///     An entry of the Import report: what happened, the Asana id and the name of the project, portfolio or goal it is about, and the name and the day in Asana of what was lost or changed, null where it
///     has none; for a dropped dependency, the name is the blocked task's and <paramref name="WaitsOn" /> the blocking one's. The id and the name are empty in an entry about the whole load.
/// </summary>
public sealed record ImportReportRow(long Id, ImportReportKind Kind, string SourceGid, string SourceName, string? Subject, DateOnly? Date, string? WaitsOn = null)
{
    /// <summary>Whether the entry is about the whole load instead of one project, portfolio or goal.</summary>
    public bool IsAboutWholeLoad => SourceGid.Length == 0;

    /// <summary>The figure the goal arrived at, for one that lost some of what it counted, <c>Subject</c> being its figure in Asana; null for nowhere and in any other entry.</summary>
    public string? Figure { get; init; }

    public static ImportReportRow From(ImportReportEntry entry) => new(entry.Id, entry.Kind, entry.SourceGid, entry.SourceName, entry.Subject, entry.Date, entry.WaitsOn) { Figure = entry.Figure };
}
