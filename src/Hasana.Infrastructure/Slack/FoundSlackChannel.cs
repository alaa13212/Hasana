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

    [JsonPropertyName("is_private")]
    public bool IsPrivate { get; init; }

    /// <summary>Whether the app was invited to it.</summary>
    [JsonPropertyName("is_member")]
    public bool HasApp { get; init; }

    /// <summary>Whether the app may not post in it; null when Slack does not say.</summary>
    [JsonPropertyName("is_read_only")]
    public bool? IsReadOnly { get; init; }

    /// <summary>Whether the app may only reply in it; null when Slack does not say.</summary>
    [JsonPropertyName("is_thread_only")]
    public bool? IsThreadOnly { get; init; }
}
