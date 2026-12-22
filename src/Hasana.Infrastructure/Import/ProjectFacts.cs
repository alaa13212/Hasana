using System.Text.Json.Nodes;
using Hasana.Domain.Calendar;
using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Import;

/// <summary>
///     What Asana holds of a project to make: the crawled project and its record, its sections, its status updates, the definitions of the custom fields, and the load it is made for.
/// </summary>
internal sealed record ProjectFacts(AsanaProject Asana, JsonObject Record, IReadOnlyDictionary<string, JsonObject> FieldDefinitions, long LoadId)
{
    public JsonArray? Sections { get; init; }

    public JsonArray? StatusUpdates { get; init; }

    public required DateTimeOffset Now { get; init; }

    public required WorkingCalendar Calendar { get; init; }
}
