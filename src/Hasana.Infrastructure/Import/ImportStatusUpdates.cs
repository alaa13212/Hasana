using Hasana.Domain.Import;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportStatusUpdates(HasanaDbContext db, IImportedWork imported, IImportPeople people, IMarkdownText markdown) : IImportStatusUpdates
{
    public async Task AddAsync(ProjectFacts facts, ProjectStructure structure, CancellationToken cancellationToken)
    {
        if (structure.Project.Kind == ProjectKind.Backlog)
            return;

        IReadOnlyList<PostedStatusUpdate> posted = PostedStatusUpdate.ListOf(facts.StatusUpdates, structure.Project.CreatedAt);
        if (posted.Count == 0)
            return;

        StatusUpdateBuilder builder = new(structure, facts.Calendar, markdown) { Authors = await people.EnsureListedAsync(posted.Select(update => update.Author).OfType<AsanaPerson>().ToList(), cancellationToken) };
        foreach (PostedStatusUpdate update in posted)
            builder.Add(update);

        await imported.AddAsync(new ImportAddition(structure.Source.LoadId, builder.Updates) { Report = builder.Report }, cancellationToken);
    }

    public async Task ReportLeftOutCommentsAsync(long loadId, CancellationToken cancellationToken)
    {
        if (!await db.StatusUpdates.IgnoreQueryFilters().AnyAsync(update => update.IsImported && update.Project.ImportLoadId == loadId, cancellationToken))
            return;

        ImportReport report = new(ImportSource.OfWhole(loadId));
        report.Add(new ReportedLoss(ImportReportKind.StatusUpdateCommentsLeftOut));
        db.ImportReportEntries.AddRange(report.Entries);
    }
}
