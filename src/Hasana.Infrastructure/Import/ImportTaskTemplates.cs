using System.Text.Json.Nodes;
using Hasana.Domain.Import;
using Hasana.Domain.Names;
using Hasana.Domain.Search;
using Hasana.Domain.TaskTemplates;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportTaskTemplates(HasanaDbContext db, IImportedWork imported, IImportPeople people, IImportFiles files, IRawCrawl crawl, IMarkdownText markdown) : IImportTaskTemplates
{
    public async Task AddAsync(BuildScope scope, StoredRawItems items, CancellationToken cancellationToken)
    {
        ImportReport left = new(scope.Source);
        JsonNode? list = await items.ReadLatestAsync(RawItemKind.TaskTemplates, scope.Source.Gid, cancellationToken);
        if (await items.IsRefusedAsync(RawItemKind.TaskTemplates, scope.Source.Gid, cancellationToken))
            left.Add(new ReportedLoss(ImportReportKind.TaskTemplatesUnavailable));

        int added = 0;
        foreach (JsonObject listed in list.RecordsOf())
        {
            if (listed.GidOf() is not { } gid)
                continue;

            if (added == TaskTemplate.MAX_PER_PROJECT)
                left.Add(new ReportedLoss(ImportReportKind.TaskTemplatePastLimit) { Template = NameOf(listed, gid) });
            else if (await ReadAsync(items, gid, cancellationToken) is { } source)
            {
                await AddAsync(scope, source, cancellationToken);
                added++;
            }
            else
                left.Add(new ReportedLoss(ImportReportKind.TaskTemplateUnavailable) { Template = NameOf(listed, gid) });
        }

        if (left.Entries.Count > 0)
            await imported.AddAsync(new ImportAddition(scope.Source.LoadId, []) { Report = left.Entries }, cancellationToken);
    }

    public async Task ListInProjectsAsync(long loadId, CancellationToken cancellationToken)
    {
        List<Arrived> arrived = await db.TaskTemplates.IgnoreQueryFilters().AsNoTracking().Where(template => template.ImportLoadId == loadId)
            .Join(db.AsanaProjects, template => template.Project!.AsanaGid, project => project.Gid, (template, project) => new { Template = template, Crawled = project })
            .OrderBy(row => row.Template.Id)
            .Select(row => new Arrived(row.Template.Id, row.Template.AsanaGid!, row.Template.Name, row.Template.ProjectId!.Value, row.Template.Project!.Name, row.Crawled.Id, row.Crawled.Gid))
            .ToListAsync(cancellationToken);
        foreach (IGrouping<long, Arrived> ofProject in arrived.GroupBy(template => template.ProjectId))
        {
            List<Listing> listings = new();
            foreach (Arrived template in ofProject)
                listings.AddRange(await ReadListingsAsync(template, cancellationToken));

            if (listings.Count > 0)
                await imported.ChangeProjectsAsync(new ImportedProjects(loadId, [ofProject.Key]), () => ListAsync(loadId, listings, cancellationToken), cancellationToken);
        }
    }

    private static string NameOf(JsonObject record, string gid) => record["name"].AsName(DisplayName.MAX_LENGTH) is { Length: > 0 } name ? name : gid;

    /// <summary>The task template <paramref name="gid" /> with the addresses of its links; null when the latest crawl holds none.</summary>
    private static async Task<TemplateSource?> ReadAsync(StoredRawItems items, string gid, CancellationToken cancellationToken)
    {
        if (await items.ReadLatestAsync(RawItemKind.TaskTemplate, gid, cancellationToken) is not JsonObject record || TemplateNode.OutlineOf(record) is not { Count: > 0 } outline)
            return null;

        List<TemplateNode> nodes = new();
        foreach (TemplateNode node in outline)
        {
            List<JsonObject> attachments = new();
            foreach (JsonObject listed in node.Attachments)
            {
                JsonObject? link = AsanaKinds.IsKeptByAsana(listed) || listed.GidOf() is not { } linkGid ? null : await items.ReadAsync(RawItemKind.TaskTemplateLink, linkGid, cancellationToken) as JsonObject;
                attachments.Add(link ?? listed);
            }

            nodes.Add(node with { Attachments = attachments });
        }

        return new TemplateSource(gid, NameOf(record, gid), nodes, items);
    }

    private async Task AddAsync(BuildScope scope, TemplateSource source, CancellationToken cancellationToken)
    {
        List<JsonObject> attachments = source.Outline.SelectMany(node => node.Attachments).ToList();
        scope.Mentioned = await people.EnsureListedAsync(source.Outline.SelectMany(node => node.Writing.Mentioned).ToList(), cancellationToken);
        scope.People = await people.EnsureListedAsync(source.Outline.SelectMany(node => node.Followers).ToList(), cancellationToken);
        long[] followerIds = scope.People.Values.Distinct().ToArray();
        HashSet<long> activeIds = (await db.People.Where(person => followerIds.Contains(person.Id) && person.DeactivatedAt == null).Select(person => person.Id).ToListAsync(cancellationToken)).ToHashSet();
        scope.AttachmentIds = await db.TakeAttachmentIdsAsync(attachments.Count, cancellationToken);
        IReadOnlyDictionary<string, StoredFile> copied = await files.CopyAsync(attachments, source.Items, cancellationToken);
        scope.Files = copied;
        ImportReport report = new(scope.Source);
        TaskTemplateBuilder builder = new(scope, activeIds, report, markdown);
        TaskTemplate template = builder.Build(source);
        try
        {
            await imported.AddAsync(new ImportAddition(scope.Source.LoadId, [template, .. builder.Attachments]) { Report = report.Entries }, cancellationToken);
        }
        catch
        {
            await files.DiscardAsync(copied.Values);
            throw;
        }
    }

    /// <summary>The projects besides its own that Asana lists the task of <paramref name="template" /> in.</summary>
    private async Task<IEnumerable<Listing>> ReadListingsAsync(Arrived template, CancellationToken cancellationToken)
    {
        JsonNode? record = await crawl.ItemsOf(template.AsanaProjectId).ReadAsync(RawItemKind.TaskTemplate, template.Gid, cancellationToken);
        return record?["template"]?["memberships"].RecordsOf().Select(membership => membership["project"]).Where(project => project.GidOf() is { } gid && gid != template.ProjectGid)
            .DistinctBy(project => project.GidOf()).Select(project => new Listing(template, project.GidOf()!, project!["name"].AsText())) ?? [];
    }

    /// <summary>Makes <paramref name="listings" />, all of templates of one project, and reports those of a project not in Hasana unless an earlier try did.</summary>
    private async Task ListAsync(long loadId, List<Listing> listings, CancellationToken cancellationToken)
    {
        string[] gids = listings.Select(listing => listing.ProjectGid).Distinct().ToArray();
        long[] templateIds = listings.Select(listing => listing.Template.Id).Distinct().ToArray();
        Dictionary<string, long> projectIds = (await db.Projects.AsNoTracking().Where(project => gids.Contains(project.AsanaGid)).OrderByDescending(project => project.Id)
                .Select(project => new { project.Id, Gid = project.AsanaGid! }).ToListAsync(cancellationToken))
            .DistinctBy(project => project.Gid).ToDictionary(project => project.Gid, project => project.Id);
        Dictionary<long, TaskTemplateTask> tasks = await db.TaskTemplateTasks.IgnoreQueryFilters().Include(task => task.Projects)
            .Where(task => templateIds.Contains(task.TaskTemplateId) && task.Depth == 0).ToDictionaryAsync(task => task.TaskTemplateId, cancellationToken);
        Arrived first = listings[0].Template;
        ImportReport report = new(new ImportSource(loadId, first.ProjectGid, first.ProjectName));
        foreach (Listing listing in listings)
        {
            if (!projectIds.TryGetValue(listing.ProjectGid, out long projectId))
                report.Add(new ReportedLoss(ImportReportKind.TaskTemplateProjectDropped, listing.ProjectName ?? listing.ProjectGid) { Template = listing.Template.Name });
            else if (tasks.TryGetValue(listing.Template.Id, out TaskTemplateTask? task) && task.Projects.All(held => held.ProjectId != projectId))
                task.Projects.Add(new TemplateTaskProject { ProjectId = projectId });
        }

        if (!await db.ImportReportEntries.AnyAsync(entry => entry.LoadId == loadId && entry.SourceGid == first.ProjectGid && entry.Kind == ImportReportKind.TaskTemplateProjectDropped, cancellationToken))
            db.ImportReportEntries.AddRange(report.Entries);
    }

    /// <summary>A Task template a load added, with the Asana id of what it was made from, and its project here and in the crawl.</summary>
    private sealed record Arrived(long Id, string Gid, string Name, long ProjectId, string ProjectName, long AsanaProjectId, string ProjectGid);

    /// <summary>A project besides its own that lists the task of <paramref name="Template" /> in Asana.</summary>
    private sealed record Listing(Arrived Template, string ProjectGid, string? ProjectName);
}
