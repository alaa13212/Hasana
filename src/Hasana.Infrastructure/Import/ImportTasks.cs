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
        List<TaskTree> trees = new();
        foreach (JsonObject task in batch.Tasks)
            trees.Add(await ReadTreeAsync(new TreeSource(scope, batch.Items, existing.ContainsKey(task.GidOf()!)), task, cancellationToken));

        List<TaskNode> nodes = trees.SelectMany(tree => tree.Nodes).ToList();
        List<TaskNode> fresh = trees.Where(tree => !existing.ContainsKey(tree.Root.Gid)).SelectMany(tree => tree.Nodes).ToList();
        scope.People = await people.EnsureAsync(fresh.SelectMany(node => node.People()).ToList(), cancellationToken);
        scope.Mentioned = await people.EnsureListedAsync(fresh.SelectMany(node => node.Mentioned()).ToList(), cancellationToken);
        scope.ActiveApprovers = await ActiveApproversAsync(fresh, scope, cancellationToken);
        if (scope.ProjectKind == ProjectKind.Backlog)
            scope.ReportedMilestones.UnionWith(await ReportedMilestonesAsync(fresh, scope.Source.LoadId, cancellationToken));

        await tags.EnsureAsync(scope.Source.LoadId, nodes, cancellationToken);
        scope.Tags = tags.TagIds;
        IReadOnlyDictionary<string, StoredFile> copied = await files.CopyAsync(fresh, batch.Items, cancellationToken);
        scope.Files = copied;
        scope.AttachmentIds = await TakeAttachmentIdsAsync(fresh.Sum(node => node.Attachments.Count), cancellationToken);
        TaskBuilder builder = new(scope, markdown);
        foreach (TaskTree tree in trees)
        {
            if (existing.TryGetValue(tree.Root.Gid, out long taskId))
                builder.AddHomeOf(taskId, tree.Root);
            else
                builder.AddListed(tree);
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

    /// <summary>Reads the listed <paramref name="task" /> and every task below it, each once.</summary>
    private async Task<TaskTree> ReadTreeAsync(TreeSource source, JsonObject task, CancellationToken cancellationToken)
    {
        List<TaskNode> nodes = new();
        HashSet<string> found = [task.GidOf()!];
        Queue<JsonObject> unread = new([task]);
        while (unread.TryDequeue(out JsonObject? next))
        {
            List<JsonObject> subtasks = await SubtasksOfAsync(source, next.GidOf()!, cancellationToken);
            nodes.Add(await ReadNodeAsync(source.Items, (next, subtasks), cancellationToken));
            foreach (JsonObject subtask in subtasks.Where(subtask => found.Add(subtask.GidOf()!)))
                unread.Enqueue(subtask);
        }

        return new TaskTree(nodes);
    }

    private static async Task<TaskNode> ReadNodeAsync(StoredRawItems items, (JsonObject Task, List<JsonObject> Subtasks) record, CancellationToken cancellationToken)
    {
        (JsonObject task, List<JsonObject> subtasks) = record;
        string gid = task.GidOf()!;
        DependencyLists described = new(await items.ReadListAsync(RawItemKind.Dependencies, gid, cancellationToken), await items.ReadListAsync(RawItemKind.Dependents, gid, cancellationToken));
        return new TaskNode(task, subtasks.Select(subtask => subtask.GidOf()!).ToList(), await items.ReadListAsync(RawItemKind.Stories, gid, cancellationToken) ?? [], await items.ReadListAsync(RawItemKind.Attachments, gid, cancellationToken) ?? [])
        {
            Dependencies = AsanaDependency.ListOf(task, described),
        };
    }

    /// <summary>The subtasks the crawl listed under the task <paramref name="parentGid" />, without those the load already made under another task when the listed task is still to be made.</summary>
    private async Task<List<JsonObject>> SubtasksOfAsync(TreeSource source, string parentGid, CancellationToken cancellationToken)
    {
        List<JsonObject> listed = (await source.Items.ReadListAsync(RawItemKind.Subtasks, parentGid, cancellationToken)).RecordsOf().Where(subtask => subtask.GidOf() is not null).ToList();
        if (listed.Count == 0 || source.IsInHasana)
            return listed;

        HashSet<string> elsewhere = await MadeUnderAnotherAsync(new SubtaskList(source.Scope.Source.LoadId, parentGid, listed), cancellationToken);
        return listed.Where(subtask => subtask.GidOf() is { } gid && !elsewhere.Contains(gid) && !source.Scope.IsPlacedElsewhere(gid, parentGid)).ToList();
    }

    /// <summary>The Asana ids of the subtasks of <paramref name="list" /> that the load already made under a task other than the one the list is of.</summary>
    private async Task<HashSet<string>> MadeUnderAnotherAsync(SubtaskList list, CancellationToken cancellationToken)
    {
        (long loadId, string parentGid, List<JsonObject> listed) = list;
        string[] gids = listed.Select(subtask => subtask.GidOf()!).ToArray();
        return (await db.Tasks.IgnoreQueryFilters().AsNoTracking()
            .Where(task => task.ImportLoadId == loadId && task.AsanaGid != null && gids.Contains(task.AsanaGid) && task.ParentId != null && task.Parent!.AsanaGid != parentGid)
            .Select(task => task.AsanaGid!).ToListAsync(cancellationToken)).ToHashSet();
    }

    private async Task<HashSet<long>> ActiveApproversAsync(List<TaskNode> fresh, BuildScope scope, CancellationToken cancellationToken)
    {
        HashSet<long> approvers = fresh.Select(node => node.ApproverGid).OfType<string>().Where(scope.People.ContainsKey).Select(gid => scope.People[gid]).ToHashSet();
        long[] ids = approvers.ToArray();
        approvers.ExceptWith(await db.People.AsNoTracking().Where(person => ids.Contains(person.Id) && person.DeactivatedAt != null).Select(person => person.Id).ToListAsync(cancellationToken));
        return approvers;
    }

    /// <summary>The Asana ids of the milestones among <paramref name="fresh" /> that the report of the load with the id <paramref name="loadId" /> lists already as made tasks.</summary>
    private Task<List<string>> ReportedMilestonesAsync(List<TaskNode> fresh, long loadId, CancellationToken cancellationToken)
    {
        string[] gids = fresh.Where(node => node.IsMilestone).Select(node => node.Gid).ToArray();
        return db.ImportReportEntries.AsNoTracking()
            .Where(entry => entry.LoadId == loadId && entry.Kind == ImportReportKind.MilestoneMadeTask && gids.Contains(entry.SubjectGid!))
            .Select(entry => entry.SubjectGid!).ToListAsync(cancellationToken);
    }

    /// <summary>The dependencies of <paramref name="fresh" />, each once, with the type and names Asana gave at either task: those the load does not keep yet, and those it keeps that lacked one.</summary>
    private async Task<List<ImportedDependency>> DependenciesAsync(List<TaskNode> fresh, ImportSource source, CancellationToken cancellationToken)
    {
        List<ImportedDependency> shown = fresh.SelectMany(node => node.Dependencies).Select(dependency => dependency.ToRow(source)).ToList();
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

    /// <summary>The next <paramref name="count" /> ids of attachments, which no other attachment gets.</summary>
    private async Task<Queue<long>> TakeAttachmentIdsAsync(int count, CancellationToken cancellationToken) => count == 0
        ? new Queue<long>()
        : new Queue<long>(await db.Database.SqlQuery<long>($"""SELECT nextval('attachments_id_seq') AS "Value" FROM generate_series(1, {count})""").ToListAsync(cancellationToken));

    private async Task<Dictionary<string, long>> ExistingAsync(IReadOnlyList<JsonObject> listed, CancellationToken cancellationToken)
    {
        string[] gids = listed.Select(task => task.GidOf()!).ToArray();
        return (await db.Tasks.IgnoreQueryFilters().AsNoTracking().Where(task => task.AsanaGid != null && gids.Contains(task.AsanaGid) && task.ParentId == null)
                .Select(task => new { task.Id, Gid = task.AsanaGid! }).ToListAsync(cancellationToken))
            .DistinctBy(task => task.Gid).ToDictionary(task => task.Gid, task => task.Id);
    }

    /// <summary>The records the crawl of the load <paramref name="LoadId" /> listed as the subtasks of the task <paramref name="ParentGid" />.</summary>
    private readonly record struct SubtaskList(long LoadId, string ParentGid, List<JsonObject> Listed);

    /// <summary>Where a listed task and the tasks below it are read from, for which project, and whether the listed task is in Hasana already.</summary>
    private readonly record struct TreeSource(BuildScope Scope, StoredRawItems Items, bool IsInHasana);
}
