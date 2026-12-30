using System.Text.Json.Nodes;
using Hasana.Application.Attachments;
using Hasana.Domain.Import;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

/// <summary>The items the Raw crawl stored of one project, or, with no project, those it shares with every project, each found and read from storage when asked for.</summary>
internal sealed class StoredRawItems(HasanaDbContext db, IAttachmentStorage storage, long? projectId)
{
    /// <summary>The content of the item of <paramref name="kind" /> about <paramref name="gid" />; null when none is stored.</summary>
    public async Task<JsonNode?> ReadAsync(RawItemKind kind, string gid, CancellationToken cancellationToken)
    {
        if (await KeyOfAsync(kind, gid, cancellationToken) is not { } key)
            return null;

        await using Stream? content = await storage.OpenAsync(key, cancellationToken);
        return content is null ? null : await JsonNode.ParseAsync(content, cancellationToken: cancellationToken);
    }

    /// <summary>As <see cref="ReadAsync" />, but null too when Asana refused the item to the latest crawl, whatever an earlier one stored.</summary>
    public async Task<JsonNode?> ReadLatestAsync(RawItemKind kind, string gid, CancellationToken cancellationToken) =>
        await ItemsOf(kind, gid).AnyAsync(item => !item.IsRefused, cancellationToken) ? await ReadAsync(kind, gid, cancellationToken) : null;

    /// <summary>Whether Asana refused the item of <paramref name="kind" /> about <paramref name="gid" /> to the latest crawl; false for one no crawl asked for.</summary>
    public Task<bool> IsRefusedAsync(RawItemKind kind, string gid, CancellationToken cancellationToken) =>
        db.RawItems.AnyAsync(item => item.ProjectId == projectId && item.IsRefused && item.Kind == kind && item.Gid == gid, cancellationToken);

    /// <summary>The lists of <paramref name="kinds" /> about any of <paramref name="gids" /> that Asana refused the latest crawl.</summary>
    public async Task<IReadOnlyList<RefusedList>> ReadRefusedAsync(RawItemKind[] kinds, string[] gids, CancellationToken cancellationToken) =>
        await db.RawItems.AsNoTracking().Where(item => item.ProjectId == projectId && item.IsRefused && kinds.Contains(item.Kind) && gids.Contains(item.Gid)).OrderBy(item => item.Kind).ThenBy(item => item.Id)
            .Select(item => new RefusedList(item.Kind, item.Gid, item.IsStored)).ToListAsync(cancellationToken);

    /// <summary>The list the item of <paramref name="kind" /> about <paramref name="gid" /> holds; null when none is stored.</summary>
    public async Task<JsonArray?> ReadListAsync(RawItemKind kind, string gid, CancellationToken cancellationToken) => await ReadAsync(kind, gid, cancellationToken) as JsonArray;

    /// <summary>The key the content of the attached file <paramref name="gid" /> is stored under; null when it is not.</summary>
    public Task<string?> FileKeyOfAsync(string gid, CancellationToken cancellationToken) => KeyOfAsync(RawItemKind.File, gid, cancellationToken);

    private Task<string?> KeyOfAsync(RawItemKind kind, string gid, CancellationToken cancellationToken) =>
        ItemsOf(kind, gid).Select(item => item.StorageKey).FirstOrDefaultAsync(cancellationToken);

    /// <summary>The stored item of <paramref name="kind" /> about <paramref name="gid" />.</summary>
    private IQueryable<RawItem> ItemsOf(RawItemKind kind, string gid) =>
        db.RawItems.AsNoTracking().Where(item => item.ProjectId == projectId && item.IsStored && item.Kind == kind && item.Gid == gid);
}
