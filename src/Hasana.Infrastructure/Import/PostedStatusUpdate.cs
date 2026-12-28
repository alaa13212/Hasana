using System.Text.Json.Nodes;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>A status update as Asana recorded it, when it was posted and by whom, null when Asana names nobody.</summary>
internal sealed record PostedStatusUpdate(JsonObject Record, DateTimeOffset At, AsanaPerson? Author)
{
    /// <summary>The Asana users who liked it.</summary>
    public IReadOnlyList<AsanaPerson> Likers { get; } = Record["likes"].RecordsOf().Select(like => AsanaPerson.Of(like["user"])).OfType<AsanaPerson>().ToList();

    /// <summary>What it says.</summary>
    public AsanaWriting Writing => AsanaWriting.TextOf(Record);

    /// <summary>The status updates among <paramref name="records" />, oldest first, one with no time counting as posted at <paramref name="untimed" />.</summary>
    public static IReadOnlyList<PostedStatusUpdate> ListOf(IEnumerable<JsonObject> records, DateTimeOffset untimed) => records
        .Select(record => new PostedStatusUpdate(record, record["created_at"].AsMoment() ?? untimed, AsanaPerson.Of(record["author"]) ?? AsanaPerson.Of(record["created_by"])))
        .OrderBy(update => update.At).ToList();
}
