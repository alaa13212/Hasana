// ReSharper disable UnusedAutoPropertyAccessor.Global -- the answer of Slack sets these, not this code.

using System.Text.Json.Serialization;

namespace Hasana.Infrastructure.Slack;

/// <summary>An account as Slack describes it.</summary>
internal sealed record SlackAccount
{
    /// <summary>Slack's id of the account of Slackbot.</summary>
    private const string SLACKBOT = "USLACKBOT";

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
}

/// <summary>The names an account gave itself, empty where it gave none, and its email, null when Slack does not tell it.</summary>
internal sealed record SlackProfile([property: JsonPropertyName("display_name")] string? DisplayName, [property: JsonPropertyName("real_name")] string? RealName, [property: JsonPropertyName("email")] string? Email);
