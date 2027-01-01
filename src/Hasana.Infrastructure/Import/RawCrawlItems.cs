using System.Text.Json.Nodes;
using Hasana.Application.Jobs;
using Hasana.Application.LiveUpdates;
using Hasana.Domain.Import;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.LiveUpdates;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class RawCrawlItems(HasanaDbContext db, IJobQueue jobs, ILiveReach reach) : IRawCrawlItems
{
    /// <summary>How many items are deleted at once, their storage keys going to one deleting job.</summary>
    private const int ITEMS_PER_BATCH = 200;

    public async Task AddAsync(FoundItems found, CancellationToken cancellationToken)
    {
        string[] paths = found.Items.Select(item => item.Path).ToArray();
        Dictionary<string, RawItem> known = await db.RawItems
            .Where(item => item.ProjectId == found.ProjectId && paths.Contains(item.Path))
            .ToDictionaryAsync(item => item.Path, cancellationToken);
        string[] files = found.Items.Where(item => item.Kind == RawItemKind.File).Select(item => item.Gid).ToArray();
        Dictionary<string, string> heldFiles = files.Length == 0
            ? []
            : (await db.RawItems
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
            row.IsRefused = false;
            row.NextPage = null;
            row.IsFetched = row.IsStored && (row.Kind == RawItemKind.File || (item.Version is not null && row.Version == item.Version));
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

            project.Name = (listed["name"]?.GetValue<string>() ?? string.Empty).CutTo(AsanaImport.MAX_NAME_LENGTH);
            project.IsArchived = listed["archived"]?.GetValue<bool>() ?? false;
        }
    }

    public async Task RemoveAsync(IQueryable<RawItem> items, CancellationToken cancellationToken)
    {
        while (true)
        {
            var batch = await items.OrderBy(item => item.Id).Take(ITEMS_PER_BATCH)
                .Select(item => new { item.Id, item.StorageKey, item.PendingKey }).ToListAsync(cancellationToken);
            if (batch.Count == 0)
                return;

            long[] ids = batch.Select(item => item.Id).ToArray();
            await db.RawItems.Where(item => ids.Contains(item.Id)).ExecuteDeleteAsync(cancellationToken);
            string[] keys = batch.Select(item => item.StorageKey).Concat(batch.Select(item => item.PendingKey).OfType<string>()).Distinct().ToArray();
            await jobs.EnqueueAsync(new ReleaseRawCrawlContent(keys), cancellationToken);
            reach.Record(db, [LiveItem.Import]);
        }
    }

    public async Task RemoveUnusedSharedAsync(CancellationToken cancellationToken)
    {
        if (await db.AsanaProjects.AnyAsync(project => !project.IsExcluded, cancellationToken)
            || await db.RawItems.AnyAsync(item => item.ProjectId != null && item.IsStored, cancellationToken))
            return;

        await RemoveAsync(db.RawItems, cancellationToken);
    }

    public IQueryable<RawItem> Refused(int round) =>
        db.RawItems.Where(item => item.IsRefused && item.Round == round && (item.ProjectId == null || !item.Project!.IsExcluded));
}
