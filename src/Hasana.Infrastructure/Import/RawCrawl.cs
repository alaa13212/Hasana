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

    public RawPortfolios Portfolios => new(db, this);

    public StoredRawItems ItemsOf(long projectId) => new(db, storage, projectId);

    public async Task<IReadOnlyDictionary<string, JsonObject>> ReadDefinitionsAsync(RawItemKind kind, CancellationToken cancellationToken)
    {
        string? key = await db.RawItems.AsNoTracking().Where(item => item.Kind == kind && item.ProjectId == null && item.IsStored).Select(item => item.StorageKey).FirstOrDefaultAsync(cancellationToken);
        if (key is null)
            return new Dictionary<string, JsonObject>();

        await using Stream? content = await storage.OpenAsync(key, cancellationToken);
        JsonNode? parsed = content is null ? null : await JsonNode.ParseAsync(content, cancellationToken: cancellationToken);
        return parsed.RecordsOf().Where(definition => definition.GidOf() is not null).DistinctBy(definition => definition.GidOf()).ToDictionary(definition => definition.GidOf()!);
    }
}
