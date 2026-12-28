using Hasana.Domain.Import;
using Hasana.Domain.Names;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>Gathers the Import report entries about one source.</summary>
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
        Template = loss.Template,
        TeamName = loss.TeamName.AsPlainName(DisplayName.MAX_LENGTH).NullIfBlank(),
        RoleNames = loss.RoleNames?.ToArray() ?? [],
        ProjectId = loss.ProjectId,
        AsanaFigure = loss.AsanaFigure,
        Figure = loss.Figure,
        Date = loss.Date,
    });

    public void AddRange(IEnumerable<ReportedLoss> losses)
    {
        foreach (ReportedLoss loss in losses)
            Add(loss);
    }
}
