using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.GitHub;

/// <summary>The organisation's read-only GitHub App; every call refuses anyone but a workspace admin.</summary>
[RemoteService]
public interface IGitHubService
{
    /// <summary>The connected app and where its webhooks go.</summary>
    Task<GitHubSettings> GetSettingsAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Connects the hand-made app of <paramref name="form" />, replacing the one connected before; refuses with
    ///     <see cref="Refusal.GitHubKeysRefused" /> or <see cref="Refusal.GitHubUnreachable" />, with <see cref="Refusal.InvalidGitHubAddress" />
    ///     when the server answers with a redirect, and with <see cref="Refusal.GitHubConnectionChanged" /> when the connection changed meanwhile.
    /// </summary>
    Task<GitHubSettings> SaveKeysAsync(GitHubKeysForm form, CancellationToken cancellationToken);

    /// <summary>What the browser posts to GitHub to create the app.</summary>
    [SecretAnswer]
    Task<GitHubManifest> StartManifestAsync(GitHubManifestForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Connects the app GitHub created, from what it sent the browser back with; refuses with <see cref="Refusal.GitHubKeysRefused" /> for a code or
    ///     state it does not know, with <see cref="Refusal.InvalidGitHubAddress" /> when the server answers with a redirect, and with
    ///     <see cref="Refusal.GitHubConnectionChanged" /> when the connection changed meanwhile.
    /// </summary>
    Task<GitHubSettings> CompleteManifestAsync(GitHubManifestAnswer answer, CancellationToken cancellationToken);

    /// <summary>Turns counting the reviews of app accounts on or off.</summary>
    Task<GitHubSettings> SwitchBotReviewsAsync(BotReviewsSwitch change, CancellationToken cancellationToken);

    /// <summary>Forgets the app.</summary>
    Task<GitHubSettings> DisconnectAsync(CancellationToken cancellationToken);
}
