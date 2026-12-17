using System.Text.Json.Nodes;
using Hasana.Application.Jobs;
using Hasana.Domain.Import;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class RawCrawlItems(HasanaDbContext db, IJobQueue jobs) : IRawCrawlItems
{
    /// <summary>How many keys one deleting job takes.</summary>
    private const int KEYS_PER_JOB = 200;

    public async Task AddAsync(FoundItems found, CancellationToken cancellationToken)
    {
        string[] paths = found.Items.Select(item => item.Path).ToArray();
        Dictionary<string, RawItem> known = await db.RawItems
            .Where(item => item.ProjectId == found.ProjectId && paths.Contains(item.Path))
            .ToDictionaryAsync(item => item.Path, cancellationToken);
        string[] files = found.Items.Where(item => item.Kind == RawItemKind.File).Select(item => item.Gid).ToArray();
        Dictionary<string, string> heldFiles = (await db.RawItems
                .Where(item => item.Kind == RawItemKind.File && item.IsStored && files.Contains(item.Gid))
                .Select(item => new { item.Gid, item.StorageKey })
                .ToListAsync(cancellationToken))
            .DistinctBy(item => item.Gid)
            .ToDictionary(item => item.Gid, item => item.StorageKey);

        foreach (FoundItem item in found.Items.DistinctBy(item => item.Path))
        {
            if (!known.TryGetValue(item.Path, out RawItem? row))
            {
                string? heldKey = item.Kind == RawItemKind.File ? heldFiles.GetValueOrDefault(item.Gid) : null;
                row = db.RawItems.Add(new RawItem
                {
                    ProjectId = found.ProjectId,
                    Kind = item.Kind,
                    Gid = item.Gid,
                    Path = item.Path,
                    StorageKey = heldKey ?? StorageKeyExtensions.NewRawCrawlKey(),
                    IsStored = heldKey is not null,
                }).Entity;
            }
            else if (row.Round == found.Round)
                continue;

            row.Round = found.Round;
            row.IsFetched = row is { Kind: RawItemKind.File, IsStored: true };
        }
    }

    public async Task MergeProjectsAsync(JsonArray projects, CancellationToken cancellationToken)
    {
        Dictionary<string, AsanaProject> known = await db.AsanaProjects.ToDictionaryAsync(project => project.Gid, cancellationToken);
        foreach (JsonObject listed in projects.OfType<JsonObject>())
        {
            string gid = listed["gid"]!.GetValue<string>();
            if (!known.TryGetValue(gid, out AsanaProject? project))
            {
                project = db.AsanaProjects.Add(new AsanaProject { Gid = gid }).Entity;
                known[gid] = project;
            }

            string name = listed["name"]?.GetValue<string>() ?? string.Empty;
            project.Name = name[..Math.Min(name.Length, AsanaImport.MAX_NAME_LENGTH)];
            project.IsArchived = listed["archived"]?.GetValue<bool>() ?? false;
        }
    }

    public async Task RemoveAsync(IQueryable<RawItem> items, CancellationToken cancellationToken)
    {
        List<RawItem> removed = await items.ToListAsync(cancellationToken);
        db.RawItems.RemoveRange(removed);
        foreach (string[] keys in removed.Select(item => item.StorageKey).Distinct().Chunk(KEYS_PER_JOB))
            await jobs.EnqueueAsync(new ReleaseRawCrawlContent(keys), cancellationToken);
    }
}
