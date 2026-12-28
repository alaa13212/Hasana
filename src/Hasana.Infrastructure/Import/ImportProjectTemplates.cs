using System.Text.Json.Nodes;
using Hasana.Domain.Import;
using Hasana.Domain.Names;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportProjectTemplates(HasanaDbContext db, IImportedWork imported, IRawCrawl crawl) : IImportProjectTemplates
{
    private static readonly ImportReportKind[] REPORTED = [ImportReportKind.ProjectTemplateLeftOut, ImportReportKind.ProjectTemplatesUnavailable, ImportReportKind.ProjectTemplateTeamsUnavailable];

    public async Task ReportAsync(long loadId, CancellationToken cancellationToken)
    {
        if (await db.ImportReportEntries.AnyAsync(entry => entry.LoadId == loadId && REPORTED.Contains(entry.Kind), cancellationToken))
            return;

        IReadOnlyDictionary<string, JsonObject> teams = await crawl.ReadDefinitionsAsync(RawItemKind.Teams, cancellationToken);
        ImportReport unread = new(ImportSource.OfWhole(loadId));
        if (await crawl.SharedItems.IsRefusedAsync(RawItemKind.Teams, string.Empty, cancellationToken))
            unread.Add(new ReportedLoss(ImportReportKind.ProjectTemplateTeamsUnavailable));

        List<Listed> templates = new();
        foreach (string teamGid in await db.RawItems.AsNoTracking().Where(item => item.Kind == RawItemKind.ProjectTemplates && item.ProjectId == null).OrderBy(item => item.Id).Select(item => item.Gid).ToListAsync(cancellationToken))
        {
            string? teamName = teams.GetValueOrDefault(teamGid)?["name"].AsText();
            if (await crawl.SharedItems.ReadLatestAsync(RawItemKind.ProjectTemplates, teamGid, cancellationToken) is { } list)
                templates.AddRange(list.RecordsOf().Where(record => record.GidOf() is not null).Select(record => new Listed(record, teamName)));
            else
                unread.Add(new ReportedLoss(ImportReportKind.ProjectTemplatesUnavailable, teamName ?? teamGid));
        }

        if (await db.ImportLoads.AnyAsync(load => load.Id == loadId && load.Kind == ImportLoadKind.Project, cancellationToken))
        {
            string? usedGid = await db.ImportLoadProjects.Where(project => project.LoadId == loadId).Select(project => project.Project.TemplateGid).FirstOrDefaultAsync(cancellationToken);
            templates.RemoveAll(template => template.Gid != usedGid);
            if (usedGid is null || templates.Count > 0)
                unread = new ImportReport(ImportSource.OfWhole(loadId));
        }

        Dictionary<string, long> newest = await NewestProjectsAsync(cancellationToken);
        List<ImportReportEntry> entries = unread.Entries.ToList();
        foreach (Listed template in templates.DistinctBy(template => template.Gid))
        {
            ImportReport report = new(new ImportSource(loadId, template.Gid, template.Name));
            report.Add(template.LossWith(newest.TryGetValue(template.Gid, out long projectId) ? projectId : null));
            entries.AddRange(report.Entries);
        }

        if (entries.Count > 0)
            await imported.AddAsync(new ImportAddition(loadId, []) { Report = entries }, cancellationToken);
    }

    /// <summary>The id of the newest project any load brought in from each project template, by the template's Asana id.</summary>
    private Task<Dictionary<string, long>> NewestProjectsAsync(CancellationToken cancellationToken) =>
        db.AsanaProjects.Where(crawled => crawled.TemplateGid != null)
            .Join(db.Projects.Where(project => project.ImportLoadId != null), crawled => crawled.Gid, project => project.AsanaGid, (crawled, project) => new { crawled.TemplateGid, project.Id, project.CreatedAt })
            .GroupBy(made => made.TemplateGid!)
            .Select(made => new { Gid = made.Key, ProjectId = made.OrderByDescending(project => project.CreatedAt).ThenByDescending(project => project.Id).First().Id })
            .ToDictionaryAsync(made => made.Gid, made => made.ProjectId, cancellationToken);

    /// <summary>Asana's record of a project template, listed for the team <paramref name="TeamName" />.</summary>
    private sealed record Listed(JsonObject Record, string? TeamName)
    {
        public string Gid => Record.GidOf()!;

        public string Name => Record["name"].AsName(DisplayName.MAX_LENGTH) is { Length: > 0 } name ? name : Gid;

        /// <summary>What the Import report says of it, the newest project made from it being the one with <paramref name="projectId" />.</summary>
        public ReportedLoss LossWith(long? projectId) => new(ImportReportKind.ProjectTemplateLeftOut)
        {
            TeamName = Record["team"]?["name"].AsText() ?? TeamName,
            RoleNames = Record["requested_roles"].RecordsOf().Select(role => role["name"].AsName(DisplayName.MAX_LENGTH)).Where(role => role.Length > 0).ToList(),
            ProjectId = projectId,
        };
    }
}
