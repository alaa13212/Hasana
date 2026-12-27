using Hasana.Domain.GitHub;

namespace Hasana.Application.GitHub;

/// <summary>The GitHub connection as a workspace admin sees it; no app when none is connected.</summary>
public sealed record GitHubSettings(ConnectedGitHubApp? App, string WebhookAddress)
{
    /// <summary>The settings once no app is connected.</summary>
    public GitHubSettings Disconnected() => this with { App = null };

    /// <summary>The settings with the reviews of bots counted or not.</summary>
    public GitHubSettings CountingBotReviews(bool isOn) => this with { App = App is null ? null : App with { ShouldCountBotReviews = isOn } };
}

/// <summary>The connected app, without its secrets.</summary>
public sealed record ConnectedGitHubApp(string ServerAddress, long AppId, string Slug, string InstallAddress, bool ShouldCountBotReviews)
{
    public static ConnectedGitHubApp From(GitHubConnection connection) =>
        new(connection.ServerAddress, connection.AppId, connection.Slug, connection.InstallAddress, connection.ShouldCountBotReviews);
}
