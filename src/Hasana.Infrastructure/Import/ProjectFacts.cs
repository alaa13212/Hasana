using System.Text.Json.Nodes;
using Hasana.Domain.Calendar;
using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Import;

/// <summary>
///     What a project is made from: the crawled project with its row of the mapping and its record, its sections, its status updates, the definitions of the custom fields, and the load
///     it is made for.
/// </summary>
internal sealed record ProjectFacts(AsanaProject Asana, ProjectMapping Mapping, JsonObject Record, IReadOnlyDictionary<string, JsonObject> FieldDefinitions, long LoadId)
{
    public JsonArray? Sections { get; init; }

    public JsonArray? StatusUpdates { get; init; }

    public required long TeamId { get; init; }

    public required DateTimeOffset Now { get; init; }

    public required WorkingCalendar Calendar { get; init; }
}
