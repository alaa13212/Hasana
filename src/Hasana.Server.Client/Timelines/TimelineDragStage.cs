using System.Text.Json.Serialization;

namespace Hasana.Server.Client.Timelines;

/// <summary>How far a drag on a Timeline has come.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TimelineDragStage>))]
public enum TimelineDragStage
{
    /// <summary>The pointer came to another day.</summary>
    Moved,

    /// <summary>The bar was let go.</summary>
    Dropped,

    /// <summary>The drag was given up, such as with Escape.</summary>
    Cancelled,

    /// <summary>Someone tried to drag a bar that stays still.</summary>
    Refused,
}
