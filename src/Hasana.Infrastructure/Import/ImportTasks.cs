using System.Text.Json.Nodes;
using Hasana.Domain;
using Hasana.Domain.Import;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportTasks(HasanaDbContext db, IImportedWork imported, IImportPeople people, IImportTags tags, IImportFiles files, IMarkdownText markdown) : IImportTasks
{
    public async Task AddAsync(ImportBatch batch, CancellationToken cancellationToken)
    {
        BuildScope scope = batch.Scope;
        List<TaskNode> nodes = new();
        foreach (JsonObject task in batch.Tasks)
            nodes.Add(await ReadNodeAsync(batch.Items, task, cancellationToken));

        Dictionary<string, long> existing = await ExistingAsync(nodes, cancellationToken);
        List<TaskNode> fresh = nodes.Where(node => !existing.ContainsKey(node.Gid)).ToList();
        scope.People = await people.EnsureAsync(fresh.SelectMany(node => node.WithDescendants()).SelectMany(node => node.People()).ToList(), cancellationToken);
        scope.ActiveApprovers = await ActiveApproversAsync(fresh, scope, cancellationToken);
        if (scope.ProjectKind == ProjectKind.Backlog)
            scope.ReportedMilestones.UnionWith(await ReportedMilestonesAsync(fresh, scope.Source.LoadId, cancellationToken));

        await tags.EnsureAsync(scope.Source.LoadId, nodes, cancellationToken);
        scope.Tags = tags.TagIds;
        IReadOnlyDictionary<string, StoredFile> copied = await files.CopyAsync(fresh, batch.Items, cancellationToken);
        scope.Files = copied;
        TaskBuilder builder = new(scope, markdown);
        foreach (TaskNode node in nodes)
        {
            if (existing.TryGetValue(node.Gid, out long taskId))
                builder.AddHomeOf(taskId, node);
            else
                builder.AddListed(node);
        }

        List<IWorkRecord> rows = [.. builder.Rows, .. tags.ListIn(scope.ProjectId, nodes)];
        List<ImportedDependency> dependencies = await NewDependenciesAsync(fresh, scope.Source, cancellationToken);
        try
        {
            await imported.AddAsync(new ImportAddition(scope.Source.LoadId, rows) { Report = builder.Report, Dependencies = dependencies }, cancellationToken);
        }
        catch
        {
            await files.DiscardAsync(copied.Values);
            throw;
        }
    }

    private static async Task<TaskNode> ReadNodeAsync(RawProjectItems items, JsonObject task, CancellationToken cancellationToken)
    {
        string gid = task["gid"]!.GetValue<string>();
        List<TaskNode> children = new();
        if (await items.ReadAsync(RawItemKind.Subtasks, gid, cancellationToken) is JsonArray subtasks)
        {
            foreach (JsonObject subtask in subtasks.OfType<JsonObject>())
                children.Add(await ReadNodeAsync(items, subtask, cancellationToken));
        }

        DependencyLists described = new(
            task["dependencies"].RecordsOf().Any() ? await items.ReadListAsync(RawItemKind.Dependencies, gid, cancellationToken) : null,
            task["dependents"].RecordsOf().Any() ? await items.ReadListAsync(RawItemKind.Dependents, gid, cancellationToken) : null);
        return new TaskNode(task, children, await items.ReadListAsync(RawItemKind.Stories, gid, cancellationToken) ?? [], await items.ReadListAsync(RawItemKind.Attachments, gid, cancellationToken) ?? [])
        {
            Dependencies = AsanaDependency.ListOf(task, described),
        };
    }

    private async Task<HashSet<long>> ActiveApproversAsync(List<TaskNode> fresh, BuildScope scope, CancellationToken cancellationToken)
    {
        HashSet<long> approvers = fresh.SelectMany(node => node.ApproverGids()).Where(scope.People.ContainsKey).Select(gid => scope.People[gid]).ToHashSet();
        long[] ids = approvers.ToArray();
        approvers.ExceptWith(await db.People.AsNoTracking().Where(person => ids.Contains(person.Id) && person.DeactivatedAt != null).Select(person => person.Id).ToListAsync(cancellationToken));
        return approvers;
    }

    /// <summary>The Asana ids of the milestones among <paramref name="fresh" /> and their subtasks that the report of the load with the id <paramref name="loadId" /> lists already as made tasks.</summary>
    private Task<List<string>> ReportedMilestonesAsync(List<TaskNode> fresh, long loadId, CancellationToken cancellationToken)
    {
        string[] gids = fresh.SelectMany(node => node.WithDescendants()).Where(node => node.IsMilestone).Select(node => node.Gid).ToArray();
        return db.ImportReportEntries.AsNoTracking()
            .Where(entry => entry.LoadId == loadId && entry.Kind == ImportReportKind.MilestoneMadeTask && gids.Contains(entry.SubjectGid!))
            .Select(entry => entry.SubjectGid!).ToListAsync(cancellationToken);
    }

    /// <summary>The dependencies of <paramref name="fresh" /> and their subtasks that the load does not hold yet from the task at their other end, each once.</summary>
    private async Task<List<ImportedDependency>> NewDependenciesAsync(List<TaskNode> fresh, ImportSource source, CancellationToken cancellationToken)
    {
        List<AsanaDependency> shown = fresh.SelectMany(node => node.WithDescendants()).SelectMany(node => node.Dependencies).DistinctBy(dependency => (dependency.Blocking.Gid, dependency.Blocked.Gid)).ToList();
        string[] blockedGids = shown.Select(dependency => dependency.Blocked.Gid).Distinct().ToArray();
        HashSet<(string, string)> held = (await db.ImportedDependencies.AsNoTracking().Where(row => row.LoadId == source.LoadId && blockedGids.Contains(row.BlockedGid))
                .Select(row => new { row.BlockingGid, row.BlockedGid }).ToListAsync(cancellationToken))
            .Select(row => (row.BlockingGid, row.BlockedGid)).ToHashSet();
        return shown.Where(dependency => !held.Contains((dependency.Blocking.Gid, dependency.Blocked.Gid))).Select(dependency => dependency.ToRow(source)).ToList();
    }

    private async Task<Dictionary<string, long>> ExistingAsync(List<TaskNode> nodes, CancellationToken cancellationToken)
    {
        string[] gids = nodes.Select(node => node.Gid).ToArray();
        return (await db.Tasks.IgnoreQueryFilters().AsNoTracking().Where(task => task.AsanaGid != null && gids.Contains(task.AsanaGid) && task.ParentId == null)
                .Select(task => new { task.Id, Gid = task.AsanaGid! }).ToListAsync(cancellationToken))
            .DistinctBy(task => task.Gid).ToDictionary(task => task.Gid, task => task.Id);
    }
}
