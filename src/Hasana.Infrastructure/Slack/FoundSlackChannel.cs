// ReSharper disable UnusedAutoPropertyAccessor.Global -- the answer of Slack sets these, not this code.

using System.Text.Json.Serialization;

namespace Hasana.Infrastructure.Slack;

/// <summary>A channel as Slack describes it; a conversation between people has no name.</summary>
internal sealed record FoundSlackChannel
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("is_archived")]
    public bool IsArchived { get; init; }

    /// <summary>Whether the app was invited to it.</summary>
    [JsonPropertyName("is_member")]
    public bool HasApp { get; init; }
}
