using System.Text.Json.Serialization;

namespace Hasana.Server.Client.Browser;

/// <summary>How far a drag on a Timeline or a Calendar view has come.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TimelineDragStage>))]
public enum TimelineDragStage
{
    /// <summary>The pointer came to another day, or left the days it was over.</summary>
    Moved,

    /// <summary>What was dragged was let go.</summary>
    Dropped,

    /// <summary>The drag was given up, such as with Escape.</summary>
    Cancelled,

    /// <summary>Someone tried to drag what stays still.</summary>
    Refused,
}
