using System.Text.Json.Nodes;

namespace Hasana.Infrastructure.Import;

/// <summary>What the crawl read of the tasks a task waits on and of those that wait on it, each null when it read none.</summary>
internal readonly record struct DependencyLists(JsonArray? Dependencies, JsonArray? Dependents);
