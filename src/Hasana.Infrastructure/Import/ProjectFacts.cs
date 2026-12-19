using System.Text.Json.Nodes;
using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Import;

/// <summary>What a project is made from: the crawled project and its record, its sections, the definitions of the custom fields, and the team and load it is made for.</summary>
internal sealed record ProjectFacts(AsanaProject Asana, JsonObject Record, JsonArray? Sections, IReadOnlyDictionary<string, JsonObject> FieldDefinitions, long TeamId, long LoadId, DateTimeOffset Now);
