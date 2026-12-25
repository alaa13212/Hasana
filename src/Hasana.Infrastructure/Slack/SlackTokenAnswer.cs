// ReSharper disable UnusedAutoPropertyAccessor.Global -- the answer of Slack sets these, not this code.

using System.Text.Json.Serialization;

namespace Hasana.Infrastructure.Slack;

/// <summary>Whose token Slack was asked about: the Slack workspace, and the bot, null when the token is a person's.</summary>
internal sealed record SlackTokenAnswer : SlackAnswer
{
    [JsonPropertyName("team_id")]
    public string? WorkspaceId { get; init; }

    [JsonPropertyName("team")]
    public string? WorkspaceName { get; init; }

    [JsonPropertyName("bot_id")]
    public string? BotId { get; init; }
}
