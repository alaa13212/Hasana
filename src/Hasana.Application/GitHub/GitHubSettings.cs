namespace Hasana.Application.GitHub;

/// <summary>The GitHub connection as a workspace admin sees it; no app when none is connected.</summary>
public sealed record GitHubSettings(ConnectedGitHubApp? App, string WebhookAddress);

/// <summary>The connected app, without its secrets.</summary>
public sealed record ConnectedGitHubApp(string ServerAddress, long AppId, string Slug, string InstallAddress, bool ShouldCountBotReviews);
