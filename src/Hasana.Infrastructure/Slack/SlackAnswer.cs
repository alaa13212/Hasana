// ReSharper disable UnusedAutoPropertyAccessor.Global -- the answer of Slack sets these, not this code.

using System.Text.Json.Serialization;

namespace Hasana.Infrastructure.Slack;

/// <summary>What Slack says to every request: whether it did as asked, and if not, its code for why.</summary>
internal record SlackAnswer
{
    [JsonPropertyName("ok")]
    public bool IsOk { get; init; }

    [JsonPropertyName("error")]
    public string? Error { get; init; }
}
