using System.Text.Json.Nodes;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>An Asana user as a record of the crawl names them: their id and the name beside it, which may be missing.</summary>
internal readonly record struct AsanaPerson(string Gid, string? Name)
{
    /// <summary>The user the record <paramref name="user" /> names; null when it names none.</summary>
    public static AsanaPerson? Of(JsonNode? user) => user.GidOf() is { } gid ? new AsanaPerson(gid, user!["name"].AsText()) : null;
}
