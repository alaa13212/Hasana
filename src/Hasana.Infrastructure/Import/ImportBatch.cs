using System.Text.Json.Nodes;

namespace Hasana.Infrastructure.Import;

/// <summary>Some of the tasks listed in a crawled project, to be added to the project made for it.</summary>
internal sealed record ImportBatch(BuildScope Scope, RawProjectItems Items, IReadOnlyList<JsonObject> Tasks);
