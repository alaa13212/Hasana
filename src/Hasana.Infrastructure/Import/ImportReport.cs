using Hasana.Domain.Import;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>Gathers the Import report entries about one source, which are saved with the rows they tell of.</summary>
internal sealed class ImportReport(ImportSource source)
{
    private readonly List<ImportReportEntry> _entries = new();

    public IReadOnlyList<ImportReportEntry> Entries => _entries;

    public void Add(ReportedLoss loss) => _entries.Add(new ImportReportEntry
    {
        LoadId = source.LoadId,
        SourceGid = source.Gid,
        SourceName = source.Name,
        Kind = loss.Kind,
        Subject = loss.Subject.AsPlainName(ImportReportEntry.MAX_SUBJECT_LENGTH).NullIfBlank(),
        SubjectGid = loss.Gid,
        WaitsOn = loss.WaitsOn.AsPlainName(ImportReportEntry.MAX_SUBJECT_LENGTH).NullIfBlank(),
        Date = loss.Date,
    });
}
