// ReSharper disable UnusedAutoPropertyAccessor.Global -- the answer of Slack sets these, not this code.

using System.Text.Json.Serialization;
using Hasana.Domain.Slack;

namespace Hasana.Infrastructure.Slack;

/// <summary>An account as Slack describes it.</summary>
internal sealed record SlackAccount
{
    /// <summary>Slack's id of the account of Slackbot.</summary>
    private const string SLACKBOT = "USLACKBOT";

    /// <summary>What Slack gives as the end of a status that has none.</summary>
    private const long NO_END = 0;

    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string? UserName { get; init; }

    [JsonPropertyName("real_name")]
    public string? RealName { get; init; }

    [JsonPropertyName("deleted")]
    public bool IsClosed { get; init; }

    [JsonPropertyName("is_bot")]
    public bool IsBot { get; init; }

    [JsonPropertyName("profile")]
    public SlackProfile? Profile { get; init; }

    /// <summary>Whether a person uses the account: it is open, and no bot's or app's.</summary>
    [JsonIgnore]
    public bool IsPersons => !IsClosed && !IsBot && Id != SLACKBOT;

    /// <summary>The name Slack shows for the account.</summary>
    [JsonIgnore]
    public string ShownName => new[] { Profile?.DisplayName, Profile?.RealName, RealName, UserName }.FirstOrDefault(name => !string.IsNullOrWhiteSpace(name)) ?? Id;

    /// <summary>Slack's name of the emoji in the status the account has at <paramref name="moment" />; null without a status.</summary>
    public string? StatusEmojiAt(DateTimeOffset moment) =>
        Profile is { StatusEmoji: { Length: > 0 } emoji } && (Profile.StatusEndsAt is null or NO_END || Profile.StatusEndsAt > moment.ToUnixTimeSeconds()) ? SlackEmoji.NameIn(emoji) : null;
}

/// <summary>The names an account gave itself, empty where it gave none, its email, null when Slack does not tell it, and its status.</summary>
internal sealed record SlackProfile([property: JsonPropertyName("display_name")] string? DisplayName, [property: JsonPropertyName("real_name")] string? RealName, [property: JsonPropertyName("email")] string? Email)
{
    /// <summary>The emoji of the status, such as ":palm_tree:"; empty without one.</summary>
    [JsonPropertyName("status_emoji")]
    public string? StatusEmoji { get; init; }

    /// <summary>When the status ends, in seconds since 1970; 0 for never.</summary>
    [JsonPropertyName("status_expiration")]
    public long? StatusEndsAt { get; init; }
}
