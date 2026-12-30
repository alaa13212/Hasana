// ReSharper disable UnusedAutoPropertyAccessor.Global -- the answer of Slack sets these, not this code.

using System.Text.Json.Serialization;

namespace Hasana.Infrastructure.Slack;

/// <summary>What Slack tells of one channel.</summary>
internal sealed record SlackChannelAnswer : SlackAnswer
{
    [JsonPropertyName("channel")]
    public FoundSlackChannel? Channel { get; init; }
}
