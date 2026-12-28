using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Import;

/// <summary>An item a crawl came across: what it holds, about what, and where it lies in a zip.</summary>
internal readonly record struct FoundItem(RawItemKind Kind, string Gid, string Path)
{
    /// <summary>What tells the item's content from what it held before; null for content that never changes or is read anew in every round.</summary>
    public string? Version { get; init; }
}
