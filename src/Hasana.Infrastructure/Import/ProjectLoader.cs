using System.Text.Json.Nodes;
using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Domain.Import;
using Hasana.Domain.Names;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Import;

internal sealed class ProjectLoader(HasanaDbContext db, IImportedWork imported, IImportPeople people, IAttachmentStorage storage, IJobQueue jobs, IMarkdownText markdown, MalwareScanSettings scanning, TimeProvider clock, ILogger<ProjectLoader> logger) : IProjectLoader
{
    /// <summary>How many listed tasks, with their subtasks, are added at once.</summary>
    private const int TASKS_PER_BATCH = 100;

    private readonly Dictionary<string, long> _tagIds = new();

    public async Task LoadAsync(ProjectLoad load, CancellationToken cancellationToken)
    {
        AsanaProject asana = await db.AsanaProjects.AsNoTracking().Include(project => project.Mapping).SingleAsync(project => project.Id == load.AsanaProjectId, cancellationToken);
        long teamId = asana.Mapping?.TeamId ?? throw new InvalidOperationException($"The crawled project {asana.Gid} has no team.");
        await imported.RemoveAsync(new ImportRemoval(load.LoadId, asana.Gid), cancellationToken);
        RawProjectItems items = await ReadItemsAsync(asana.Id, cancellationToken);
        JsonObject record = await items.ReadAsync(RawItemKind.Project, asana.Gid, cancellationToken) as JsonObject ?? throw new InvalidOperationException($"The crawl holds no record of the project {asana.Gid}.");
        ProjectStructure structure = await AddStructureAsync(new ProjectFacts(asana, record, await items.ReadAsync(RawItemKind.Sections, asana.Gid, cancellationToken) as JsonArray,
            await ReadFieldDefinitionsAsync(cancellationToken), teamId, load.LoadId, clock.GetUtcNow()), cancellationToken);
        BuildScope scope = new()
        {
            LoadId = load.LoadId,
            StarterId = load.StarterId,
            Now = clock.GetUtcNow(),
            ProjectId = structure.Project.Id,
            ProjectGid = asana.Gid,
            TeamId = teamId,
            IsScanning = scanning.IsEnabled,
            SectionIds = structure.SectionIds,
            Fields = structure.Fields,
        };
        Dictionary<string, JsonObject> tagDefinitions = await ReadDefinitionsAsync(RawItemKind.Tags, cancellationToken);
        HashSet<long> listedTags = new();
        JsonArray listed = await items.ReadAsync(RawItemKind.Tasks, asana.Gid, cancellationToken) as JsonArray ?? [];
        foreach (JsonObject[] chunk in listed.OfType<JsonObject>().Chunk(TASKS_PER_BATCH))
            await LoadBatchAsync(new Batch(scope, items, chunk, tagDefinitions, listedTags), cancellationToken);
    }

    private async Task<RawProjectItems> ReadItemsAsync(long projectId, CancellationToken cancellationToken)
    {
        Dictionary<(RawItemKind Kind, string Gid), string> keys = (await db.RawItems.AsNoTracking().Where(item => item.ProjectId == projectId && item.IsStored)
                .Select(item => new { item.Kind, item.Gid, item.StorageKey }).ToListAsync(cancellationToken))
            .ToDictionary(item => (item.Kind, item.Gid), item => item.StorageKey);
        return new RawProjectItems(storage, keys);
    }

    private async Task<Dictionary<string, JsonObject>> ReadDefinitionsAsync(RawItemKind kind, CancellationToken cancellationToken)
    {
        string? key = await db.RawItems.AsNoTracking().Where(item => item.Kind == kind && item.ProjectId == null && item.IsStored).Select(item => item.StorageKey).FirstOrDefaultAsync(cancellationToken);
        if (key is null)
            return new Dictionary<string, JsonObject>();

        await using Stream? content = await storage.OpenAsync(key, cancellationToken);
        JsonNode? parsed = content is null ? null : await JsonNode.ParseAsync(content, cancellationToken: cancellationToken);
        return parsed.RecordsOf().Where(definition => definition.GidOf() is not null).DistinctBy(definition => definition.GidOf()).ToDictionary(definition => definition.GidOf()!);
    }

    private Task<Dictionary<string, JsonObject>> ReadFieldDefinitionsAsync(CancellationToken cancellationToken) => ReadDefinitionsAsync(RawItemKind.CustomFields, cancellationToken);

    private async Task<ProjectStructure> AddStructureAsync(ProjectFacts facts, CancellationToken cancellationToken)
    {
        ProjectStructure structure = new(facts);
        if (structure.IsPrivateToMembers)
        {
            IReadOnlyDictionary<string, long> members = await people.EnsureAsync(facts.Record["members"].RecordsOf().Select(AsanaPersonOf).OfType<AsanaPerson>().ToList(), cancellationToken);
            foreach (long personId in members.Values.Distinct())
                structure.Project.Members.Add(new ProjectMember { PersonId = personId });
        }

        await imported.AddAsync(facts.LoadId, structure.Rows(), cancellationToken);
        structure.ReadIds();
        return structure;
    }

    private async Task LoadBatchAsync(Batch batch, CancellationToken cancellationToken)
    {
        BuildScope scope = batch.Scope;
        List<TaskNode> nodes = new();
        foreach (JsonObject task in batch.Tasks)
            nodes.Add(await ReadNodeAsync(batch.Items, task, cancellationToken));

        Dictionary<string, long> existing = await ExistingAsync(nodes, cancellationToken);
        List<TaskNode> fresh = nodes.Where(node => !existing.ContainsKey(node.Gid)).ToList();
        scope.People = await people.EnsureAsync(fresh.SelectMany(node => node.WithDescendants()).SelectMany(PeopleOf).ToList(), cancellationToken);
        await EnsureTagsAsync(nodes, batch, cancellationToken);
        scope.Tags = _tagIds;
        Dictionary<string, StoredFile> files = await CopyFilesAsync(fresh, batch.Items, cancellationToken);
        scope.Files = files;
        TaskBuilder builder = new(scope, markdown);
        foreach (TaskNode node in nodes)
        {
            if (existing.TryGetValue(node.Gid, out long taskId))
                builder.AddHomeOf(taskId, node);
            else
                builder.AddListed(node);
        }

        List<object> rows = [.. builder.Rows, .. ListTags(nodes, batch)];
        await AddAsync(new AddedBatch(scope.LoadId, rows, files), cancellationToken);
    }

    private async Task AddAsync(AddedBatch batch, CancellationToken cancellationToken)
    {
        try
        {
            await imported.AddAsync(batch.LoadId, batch.Rows, cancellationToken);
        }
        catch
        {
            foreach (StoredFile file in batch.Files.Values)
                await DeleteQuietlyAsync(file.Key);

            throw;
        }

        if (scanning.IsEnabled)
        {
            foreach (StoredFile file in batch.Files.Values)
                await jobs.EnqueueAsync(new ScanAttachment(file.Key), cancellationToken);
        }
    }

    private async Task DeleteQuietlyAsync(string key)
    {
        try
        {
            await storage.DeleteAsync(key, CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Asana import: a file copied for an import that did not go on could not be deleted. Key={Key}", key);
        }
    }

    private async Task<TaskNode> ReadNodeAsync(RawProjectItems items, JsonObject task, CancellationToken cancellationToken)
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

    private async Task<Dictionary<string, long>> ExistingAsync(List<TaskNode> nodes, CancellationToken cancellationToken)
    {
        string[] gids = nodes.Select(node => node.Gid).ToArray();
        return (await db.Tasks.IgnoreQueryFilters().AsNoTracking().Where(task => task.AsanaGid != null && gids.Contains(task.AsanaGid) && task.ParentId == null)
                .Select(task => new { task.Id, Gid = task.AsanaGid! }).ToListAsync(cancellationToken))
            .DistinctBy(task => task.Gid).ToDictionary(task => task.Gid, task => task.Id);
    }

    private static IEnumerable<AsanaPerson> PeopleOf(TaskNode node)
    {
        JsonObject task = node.Task;
        IEnumerable<JsonNode?> users = [task["assignee"], .. task["followers"].RecordsOf(), .. task["likes"].RecordsOf().Select(like => like["user"]),
            .. node.Stories.RecordsOf().Select(story => story["created_by"]), .. node.Stories.RecordsOf().SelectMany(story => story["likes"].RecordsOf().Select(like => like["user"]))];
        return users.Select(AsanaPersonOf).OfType<AsanaPerson>();
    }

    private static AsanaPerson? AsanaPersonOf(JsonNode? user) => user.GidOf() is { } gid ? new AsanaPerson(gid, user!["name"].AsText()) : null;

    private async Task EnsureTagsAsync(List<TaskNode> nodes, Batch batch, CancellationToken cancellationToken)
    {
        Dictionary<string, string?> wanted = nodes.SelectMany(node => node.WithDescendants()).SelectMany(node => node.Task["tags"].RecordsOf())
            .Where(tag => tag.GidOf() is { } gid && !_tagIds.ContainsKey(gid)).DistinctBy(tag => tag.GidOf()).ToDictionary(tag => tag.GidOf()!, tag => tag["name"].AsText());
        if (wanted.Count == 0)
            return;

        List<Tag> all = await db.Tags.AsNoTracking().ToListAsync(cancellationToken);
        List<Tag> made = new();
        List<(string Gid, Tag Tag)> matched = new();
        foreach ((string gid, string? listedName) in wanted)
        {
            JsonObject? definition = batch.TagDefinitions.GetValueOrDefault(gid);
            string name = (definition?["name"].AsText() ?? listedName ?? string.Empty).AsPlainName(DisplayName.MAX_LENGTH);
            if (name.Length == 0)
                continue;

            Tag tag = all.Concat(made).FirstOrDefault(candidate => candidate.AsanaGid == gid || string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase))
                      ?? NewTag(new TagFacts(gid, name, definition?["color"].AsText(), batch.Scope.LoadId), all.Concat(made).ToList());
            if (tag.Id == 0 && !made.Contains(tag))
                made.Add(tag);

            matched.Add((gid, tag));
        }

        if (made.Count > 0)
            await imported.AddAsync(batch.Scope.LoadId, made, cancellationToken);

        foreach ((string gid, Tag tag) in matched)
            _tagIds[gid] = tag.Id;
    }

    private static Tag NewTag(TagFacts facts, List<Tag> taken) => new()
    {
        Name = facts.Name,
        Colour = AsanaTagColours.Nearest(facts.Colour) ?? Tag.LeastUsedColour(taken.Select(other => other.Colour).ToList()),
        ImportLoadId = facts.LoadId,
        AsanaGid = facts.Gid,
    };

    private IEnumerable<ProjectTag> ListTags(List<TaskNode> nodes, Batch batch)
    {
        IEnumerable<long> used = nodes.SelectMany(node => node.WithDescendants()).SelectMany(node => node.Task["tags"].RecordsOf())
            .Select(tag => tag.GidOf()).OfType<string>().Where(_tagIds.ContainsKey).Select(gid => _tagIds[gid]).Distinct();
        return used.Where(batch.ListedTags.Add).Select(tagId => new ProjectTag { ProjectId = batch.Scope.ProjectId, TagId = tagId });
    }

    private async Task<Dictionary<string, StoredFile>> CopyFilesAsync(List<TaskNode> fresh, RawProjectItems items, CancellationToken cancellationToken)
    {
        Dictionary<string, StoredFile> files = new();
        foreach (JsonObject attachment in fresh.SelectMany(node => node.WithDescendants()).SelectMany(node => node.Attachments.RecordsOf()))
        {
            if (attachment.GidOf() is not { } gid || files.ContainsKey(gid) || items.FileKeyOf(gid) is not { } rawKey)
                continue;

            await using Stream? content = await storage.OpenAsync(rawKey, cancellationToken);
            if (content is null)
                continue;

            string key = StorageKeyExtensions.NewStorageKey();
            await storage.SaveAsync(key, content, cancellationToken);
            files[gid] = new StoredFile(key, content.Length);
        }

        return files;
    }

    private sealed record AddedBatch(long LoadId, List<object> Rows, Dictionary<string, StoredFile> Files);

    private sealed record Batch(BuildScope Scope, RawProjectItems Items, JsonObject[] Tasks, IReadOnlyDictionary<string, JsonObject> TagDefinitions, HashSet<long> ListedTags);

    private sealed record TagFacts(string Gid, string Name, string? Colour, long LoadId);
}
