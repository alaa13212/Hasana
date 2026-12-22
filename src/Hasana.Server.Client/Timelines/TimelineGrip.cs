using System.Text.Json.Serialization;

namespace Hasana.Server.Client.Timelines;

/// <summary>The part of a bar someone drags on a Timeline.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TimelineGrip>))]
public enum TimelineGrip
{
    /// <summary>The whole bar or diamond, which moves every date it has.</summary>
    Bar,

    /// <summary>The start edge, which moves the start date.</summary>
    Start,

    /// <summary>The end edge, which moves the Due date.</summary>
    Due,
}
