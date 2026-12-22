using Hasana.Domain.Import;

namespace Hasana.Application.Import;

/// <summary>
///     An entry of the Import report: what happened, the Asana id and the name of the project it is about, and the name and the day in Asana of what was lost or changed, null where it
///     has none. An entry about the whole load has an empty id and name.
/// </summary>
public sealed record ImportReportRow(long Id, ImportReportKind Kind, string SourceGid, string SourceName, string? Subject, DateOnly? Date)
{
    public static ImportReportRow From(ImportReportEntry entry) => new(entry.Id, entry.Kind, entry.SourceGid, entry.SourceName, entry.Subject, entry.Date);
}
