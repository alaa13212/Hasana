using System.Text.Json.Nodes;
using Hasana.Application.Attachments;
using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Import;

/// <summary>The stored items of one crawled project, each read from storage when asked for.</summary>
internal sealed class RawProjectItems(IAttachmentStorage storage, IReadOnlyDictionary<(RawItemKind Kind, string Gid), string> keys)
{
    /// <summary>The content of the item of <paramref name="kind" /> about <paramref name="gid" />; null when none is stored.</summary>
    public async Task<JsonNode?> ReadAsync(RawItemKind kind, string gid, CancellationToken cancellationToken)
    {
        if (!keys.TryGetValue((kind, gid), out string? key))
            return null;

        await using Stream? content = await storage.OpenAsync(key, cancellationToken);
        return content is null ? null : await JsonNode.ParseAsync(content, cancellationToken: cancellationToken);
    }

    /// <summary>The key the content of the attached file <paramref name="gid" /> is stored under; null when it is not.</summary>
    public string? FileKeyOf(string gid) => keys.GetValueOrDefault((RawItemKind.File, gid));
}
