using System.Text.Json.Nodes;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>An Asana user, or an Asana team a portfolio or goal is shared with, as a record of the crawl names them: their id and the name beside it, which may be missing.</summary>
internal readonly record struct AsanaPerson(string Gid, string? Name)
{
    /// <summary>The user or team that <paramref name="record" /> names; null when it names none.</summary>
    public static AsanaPerson? Of(JsonNode? record) => record.GidOf() is { } gid ? new AsanaPerson(gid, record!["name"].AsText()) : null;
}
