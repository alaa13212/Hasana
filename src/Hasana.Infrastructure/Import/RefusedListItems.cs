using System.Text.Json.Nodes;
using Hasana.Application.Attachments;
using Hasana.Domain.Import;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class RefusedListItems(HasanaDbContext db, IAttachmentStorage storage) : IRefusedListItems
{
    /// <summary>How many lists are read before the items they show are kept.</summary>
    private const int LISTS_PER_BATCH = 20;

    public async Task KeepAsync(int round, CancellationToken cancellationToken)
    {
        IQueryable<RawItem> lists = StoredLists(round);
        List<long> projectIds = await lists.Where(list => list.IsRefused && !list.Project!.IsExcluded && !list.Project.IsUnavailable)
            .Select(list => list.ProjectId!.Value).Distinct().ToListAsync(cancellationToken);
        foreach (long projectId in projectIds)
            await KeepInProjectAsync(projectId, round, cancellationToken);
    }

    private async Task KeepInProjectAsync(long projectId, int round, CancellationToken cancellationToken)
    {
        IQueryable<RawItem> lists = StoredLists(round).Where(list => list.ProjectId == projectId);
        Queue<long> unread = new(await lists.Where(list => list.IsRefused).Select(list => list.Id).ToListAsync(cancellationToken));
        HashSet<long> found = unread.ToHashSet();
        while (unread.Count > 0)
        {
            List<long> batch = new();
            while (batch.Count < LISTS_PER_BATCH && unread.TryDequeue(out long id))
                batch.Add(id);

            string[] paths = await ReadPathsAsync(await lists.Where(list => batch.Contains(list.Id)).ToListAsync(cancellationToken), cancellationToken);
            await db.ChangeHoldingImportAsync(() => db.RawItems
                .Where(item => item.ProjectId == projectId && item.Round < round && paths.Contains(item.Path)
                               && !db.RawItems.Any(other => other.ProjectId == projectId && other.Round == round && other.Gid == item.Gid))
                .ExecuteUpdateAsync(set => set.SetProperty(item => item.Round, round).SetProperty(item => item.IsFetched, item => item.IsStored || item.IsRefused).SetProperty(item => item.NextPage, (string?)null), cancellationToken));
            foreach (long id in await lists.Where(list => paths.Contains(list.Path)).Select(list => list.Id).ToListAsync(cancellationToken))
            {
                if (found.Add(id))
                    unread.Enqueue(id);
            }
        }
    }

    /// <summary>The lists of <paramref name="round" /> that stay with what they show and have a stored copy.</summary>
    private IQueryable<RawItem> StoredLists(int round)
    {
        RawItemKind[] kinds = AsanaKinds.ListsKeptWithFound;
        return db.RawItems.AsNoTracking().Where(item => item.ProjectId != null && item.Round == round && item.IsStored && kinds.Contains(item.Kind));
    }

    /// <summary>The paths of the items the stored copies of <paramref name="lists" /> show.</summary>
    private async Task<string[]> ReadPathsAsync(List<RawItem> lists, CancellationToken cancellationToken)
    {
        HashSet<string> paths = new();
        foreach (RawItem list in lists)
        {
            await using Stream? content = await storage.OpenAsync(list.StorageKey, cancellationToken);
            if (content is not null && await JsonNode.ParseAsync(content, cancellationToken: cancellationToken) is JsonArray records)
                paths.UnionWith(AsanaKinds.Of(list.Kind).Find(records.OfType<JsonObject>()).Select(item => item.Path));
        }

        return paths.ToArray();
    }
}
