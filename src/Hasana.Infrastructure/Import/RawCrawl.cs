using System.Text.Json;
using System.Text.Json.Nodes;
using Hasana.Application.Attachments;
using Hasana.Domain.Import;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class RawCrawl(HasanaDbContext db, IAttachmentStorage storage) : IRawCrawl
{
    public StoredRawItems SharedItems => new(db, storage, null);

    public RawPortfolios Portfolios => new(this);

    public StoredRawItems ItemsOf(long projectId) => new(db, storage, projectId);

    public async Task<IReadOnlyDictionary<string, JsonObject>> ReadDefinitionsAsync(RawItemKind kind, CancellationToken cancellationToken)
    {
        await using Stream? content = await OpenDefinitionsAsync(kind, cancellationToken);
        JsonNode? parsed = content is null ? null : await JsonNode.ParseAsync(content, cancellationToken: cancellationToken);
        return parsed.RecordsOf().Where(definition => definition.GidOf() is not null).DistinctBy(definition => definition.GidOf()).ToDictionary(definition => definition.GidOf()!);
    }

    public async Task<JsonObject?> FindDefinitionAsync(RawItemKind kind, string gid, CancellationToken cancellationToken)
    {
        await using Stream? content = await OpenDefinitionsAsync(kind, cancellationToken);
        if (content is null)
            return null;

        await foreach (JsonObject? definition in JsonSerializer.DeserializeAsyncEnumerable<JsonObject>(content, cancellationToken: cancellationToken))
        {
            if (definition.GidOf() == gid)
                return definition;
        }

        return null;
    }

    /// <summary>The stored list of <paramref name="kind" /> that every project shares; null when none is stored.</summary>
    private async Task<Stream?> OpenDefinitionsAsync(RawItemKind kind, CancellationToken cancellationToken)
    {
        string? key = await db.RawItems.AsNoTracking().Where(item => item.Kind == kind && item.ProjectId == null && item.IsStored).Select(item => item.StorageKey).FirstOrDefaultAsync(cancellationToken);
        return key is null ? null : await storage.OpenAsync(key, cancellationToken);
    }
}
