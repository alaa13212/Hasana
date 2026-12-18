using System.Text.Json.Nodes;

namespace Hasana.Infrastructure.Import;

/// <summary>One page of a list Asana answers, with the offset of the page after it; null on the last.</summary>
internal readonly record struct AsanaPage(JsonArray Records, string? Next);
