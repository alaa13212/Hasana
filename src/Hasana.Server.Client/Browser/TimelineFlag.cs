using System.Text.Json.Serialization;

namespace Hasana.Server.Client.Browser;

/// <summary>The date of a project that someone drags by its name in a Timeline's header.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TimelineFlag>))]
public enum TimelineFlag
{
    /// <summary>The project's start date.</summary>
    Start,

    /// <summary>The project's Target finish.</summary>
    TargetFinish,
}
