// ReSharper disable UnusedAutoPropertyAccessor.Global -- the answer of Slack sets these, not this code.

using System.Text.Json.Serialization;

namespace Hasana.Infrastructure.Slack;

/// <summary>What Slack gives for the code of a sign-in: the ID token that names the account.</summary>
internal sealed record SlackSignInTokens : SlackAnswer
{
    [JsonPropertyName("id_token")]
    public string? IdToken { get; init; }
}
