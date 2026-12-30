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

    /// <summary>The lists of the project that Asana refused the latest crawl.</summary>
    public IReadOnlyList<RefusedList> RefusedLists { get; init; } = [];

    /// <summary>The ids of the people its notes mention and the crawl lists, by the Asana ids of their users.</summary>
    public IReadOnlyDictionary<string, long> Mentioned { get; init; } = new Dictionary<string, long>();

    public AsanaWriting Notes => AsanaWriting.NotesOf(Record);

    public required DateTimeOffset Now { get; init; }

    public required WorkingCalendar Calendar { get; init; }
}
