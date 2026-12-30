// ReSharper disable UnusedAutoPropertyAccessor.Global -- the answer of Slack sets these, not this code.

using System.Text.Json.Serialization;

namespace Hasana.Infrastructure.Slack;

/// <summary>What Slack tells of one account.</summary>
internal sealed record SlackAccountAnswer : SlackAnswer
{
    [JsonPropertyName("user")]
    public SlackAccount? Account { get; init; }
}
