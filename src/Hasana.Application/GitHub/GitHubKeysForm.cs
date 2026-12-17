using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.GitHub;

namespace Hasana.Application.GitHub;

/// <summary>What a workspace admin types to connect an app they made by hand.</summary>
public sealed class GitHubKeysForm
{
    public const int MAX_KEY_LENGTH = 10_000;
    public const int MAX_SECRET_LENGTH = 200;

    /// <summary>The address of github.com or a GitHub Enterprise Server.</summary>
    [WebAddress(Refusal.InvalidGitHubAddress)]
    public string ServerAddress { get; set; } = GitHubConnection.PUBLIC_SERVER;

    [Chosen(Refusal.MissingGitHubAppId)]
    [PositiveNumber(Refusal.MissingGitHubAppId)]
    public int? AppId { get; set; }

    /// <summary>The PEM private key GitHub generated; stored encrypted and never shown again.</summary>
    [RequiredText(Refusal.MissingGitHubPrivateKey, MAX_KEY_LENGTH)]
    public string PrivateKey { get; set; } = string.Empty;

    /// <summary>The secret typed into the app's webhook; stored encrypted and never shown again.</summary>
    [RequiredText(Refusal.MissingGitHubWebhookSecret, MAX_SECRET_LENGTH)]
    public string WebhookSecret { get; set; } = string.Empty;
}
