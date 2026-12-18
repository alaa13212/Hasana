using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Import;

/// <summary>An item a crawl came across: what it holds, about what, and where it lies in a zip.</summary>
internal readonly record struct FoundItem(RawItemKind Kind, string Gid, string Path);
