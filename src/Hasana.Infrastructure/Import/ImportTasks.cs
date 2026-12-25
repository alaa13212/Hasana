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
        Dictionary<string, long> existing = await ExistingAsync(batch.Tasks, cancellationToken);
        List<TaskNode> nodes = new();
        foreach (JsonObject task in batch.Tasks)
        {
            string gid = task.GidOf()!;
            nodes.Add(await ReadNodeAsync(new TaskTree(scope, batch.Items, gid) { IsInHasana = existing.ContainsKey(gid) }, task, cancellationToken));
        }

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
        List<ImportedDependency> dependencies = await DependenciesAsync(fresh, scope.Source, cancellationToken);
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

    private async Task<TaskNode> ReadNodeAsync(TaskTree tree, JsonObject task, CancellationToken cancellationToken)
    {
        string gid = task.GidOf()!;
        StoredRawItems items = tree.Items;
        List<TaskNode> children = new();
        foreach (JsonObject subtask in await SubtasksOfAsync(tree, gid, cancellationToken))
            children.Add(await ReadNodeAsync(tree, subtask, cancellationToken));

        DependencyLists described = new(await items.ReadListAsync(RawItemKind.Dependencies, gid, cancellationToken), await items.ReadListAsync(RawItemKind.Dependents, gid, cancellationToken));
        return new TaskNode(task, children, await items.ReadListAsync(RawItemKind.Stories, gid, cancellationToken) ?? [], await items.ReadListAsync(RawItemKind.Attachments, gid, cancellationToken) ?? [])
        {
            Dependencies = AsanaDependency.ListOf(task, described),
        };
    }

    /// <summary>The subtasks the crawl listed under the task <paramref name="parentGid" /> that <paramref name="tree" /> takes there.</summary>
    private async Task<List<JsonObject>> SubtasksOfAsync(TaskTree tree, string parentGid, CancellationToken cancellationToken)
    {
        List<JsonObject> listed = (await tree.Items.ReadListAsync(RawItemKind.Subtasks, parentGid, cancellationToken)).RecordsOf().ToList();
        if (listed.Count == 0)
            return listed;

        HashSet<string> elsewhere = tree.IsInHasana ? [] : await MadeUnderAnotherAsync(new SubtaskList(tree.LoadId, parentGid, listed), cancellationToken);
        return listed.Where(subtask => subtask.GidOf() is { } gid && !elsewhere.Contains(gid) && tree.Take(gid, parentGid)).ToList();
    }

    /// <summary>The Asana ids of the subtasks of <paramref name="list" /> that the load already made under a task other than the one the list is of.</summary>
    private async Task<HashSet<string>> MadeUnderAnotherAsync(SubtaskList list, CancellationToken cancellationToken)
    {
        (long loadId, string parentGid, List<JsonObject> listed) = list;
        string[] gids = listed.Select(subtask => subtask.GidOf()).OfType<string>().ToArray();
        return (await db.Tasks.IgnoreQueryFilters().AsNoTracking()
            .Where(task => task.ImportLoadId == loadId && task.AsanaGid != null && gids.Contains(task.AsanaGid) && task.ParentId != null && task.Parent!.AsanaGid != parentGid)
            .Select(task => task.AsanaGid!).ToListAsync(cancellationToken)).ToHashSet();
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

    /// <summary>The dependencies of <paramref name="fresh" /> and their subtasks, each once, with the type and names Asana gave at either task: those the load does not keep yet, and those it keeps that lacked one.</summary>
    private async Task<List<ImportedDependency>> DependenciesAsync(List<TaskNode> fresh, ImportSource source, CancellationToken cancellationToken)
    {
        List<ImportedDependency> shown = fresh.SelectMany(node => node.WithDescendants()).SelectMany(node => node.Dependencies).Select(dependency => dependency.ToRow(source)).ToList();
        string[] blockedGids = shown.Select(row => row.BlockedGid).Distinct().ToArray();
        Dictionary<(string, string), ImportedDependency> kept = await db.ImportedDependencies.AsNoTracking().Where(row => row.LoadId == source.LoadId && blockedGids.Contains(row.BlockedGid))
            .ToDictionaryAsync(row => (row.BlockingGid, row.BlockedGid), cancellationToken);
        HashSet<ImportedDependency> changed = new();
        foreach (ImportedDependency row in shown)
        {
            (string, string) ends = (row.BlockingGid, row.BlockedGid);
            if (kept.TryAdd(ends, row) || kept[ends].FillFrom(row))
                changed.Add(kept[ends]);
        }

        return changed.ToList();
    }

    private async Task<Dictionary<string, long>> ExistingAsync(IReadOnlyList<JsonObject> listed, CancellationToken cancellationToken)
    {
        string[] gids = listed.Select(task => task.GidOf()!).ToArray();
        return (await db.Tasks.IgnoreQueryFilters().AsNoTracking().Where(task => task.AsanaGid != null && gids.Contains(task.AsanaGid) && task.ParentId == null)
                .Select(task => new { task.Id, Gid = task.AsanaGid! }).ToListAsync(cancellationToken))
            .DistinctBy(task => task.Gid).ToDictionary(task => task.Gid, task => task.Id);
    }

    /// <summary>The records the crawl of the load <paramref name="LoadId" /> listed as the subtasks of the task <paramref name="ParentGid" />.</summary>
    private readonly record struct SubtaskList(long LoadId, string ParentGid, List<JsonObject> Listed);
}
