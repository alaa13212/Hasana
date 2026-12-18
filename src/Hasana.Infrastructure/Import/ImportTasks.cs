using System.Text.Json.Nodes;
using Hasana.Domain;
using Hasana.Domain.Import;
using Hasana.Domain.Search;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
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
        await tags.EnsureAsync(scope.LoadId, nodes, cancellationToken);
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
        try
        {
            await imported.AddAsync(scope.LoadId, rows, cancellationToken);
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

        return new TaskNode(task, children, await items.ReadAsync(RawItemKind.Stories, gid, cancellationToken) as JsonArray ?? [], await items.ReadAsync(RawItemKind.Attachments, gid, cancellationToken) as JsonArray ?? []);
    }

    private async Task<HashSet<long>> ActiveApproversAsync(List<TaskNode> fresh, BuildScope scope, CancellationToken cancellationToken)
    {
        long[] approverIds = fresh.SelectMany(node => node.WithDescendants()).Where(node => node.IsApproval).Select(node => node.AssigneeGid)
            .OfType<string>().Distinct().Where(scope.People.ContainsKey).Select(gid => scope.People[gid]).ToArray();
        return (await db.People.AsNoTracking().Where(person => approverIds.Contains(person.Id) && person.DeactivatedAt == null).Select(person => person.Id).ToListAsync(cancellationToken)).ToHashSet();
    }

    private async Task<Dictionary<string, long>> ExistingAsync(List<TaskNode> nodes, CancellationToken cancellationToken)
    {
        string[] gids = nodes.Select(node => node.Gid).ToArray();
        return (await db.Tasks.IgnoreQueryFilters().AsNoTracking().Where(task => task.AsanaGid != null && gids.Contains(task.AsanaGid) && task.ParentId == null)
                .Select(task => new { task.Id, Gid = task.AsanaGid! }).ToListAsync(cancellationToken))
            .DistinctBy(task => task.Gid).ToDictionary(task => task.Gid, task => task.Id);
    }
}
