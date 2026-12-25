using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Slack;

namespace Hasana.Application.Slack;

/// <summary>The keys of a Slack app, as a workspace admin copies them from Slack; the token and the secret are stored encrypted and never shown again.</summary>
public sealed class SlackKeysForm
{
    public const int MAX_SECRET_LENGTH = 500;

    [RequiredText(Refusal.MissingSlackToken, MAX_SECRET_LENGTH)]
    public string BotToken { get; set; } = string.Empty;

    [RequiredText(Refusal.MissingSlackClientId, SlackConnection.MAX_CLIENT_ID_LENGTH)]
    public string ClientId { get; set; } = string.Empty;

    [RequiredText(Refusal.MissingSlackClientSecret, MAX_SECRET_LENGTH)]
    public string ClientSecret { get; set; } = string.Empty;
}
