using System.ComponentModel.DataAnnotations;

namespace Hasana.Domain.GitHub;

/// <summary>The organisation's read-only GitHub App, at most one.</summary>
public sealed class GitHubConnection
{
    public const int MAX_ADDRESS_LENGTH = 200;
    public const int MAX_SLUG_LENGTH = 100;

    /// <summary>The address of github.com.</summary>
    public const string PUBLIC_SERVER = "https://github.com";

    public long Id { get; set; }

    /// <summary>The address of the GitHub server without a trailing slash, github.com or a GitHub Enterprise Server.</summary>
    [StringLength(MAX_ADDRESS_LENGTH)] public string ServerAddress { get; set; } = PUBLIC_SERVER;

    public long AppId { get; set; }

    /// <summary>The name of the app in its GitHub addresses.</summary>
    [StringLength(MAX_SLUG_LENGTH)] public string Slug { get; set; } = string.Empty;

    /// <summary>The app's private key, encrypted.</summary>
    public string PrivateKey { get; set; } = string.Empty;

    /// <summary>The secret that signs the app's webhooks, encrypted.</summary>
    public string WebhookSecret { get; set; } = string.Empty;

    /// <summary>Whether reviews by GitHub App accounts count where GitHub itself asks for no review.</summary>
    public bool ShouldCountBotReviews { get; set; }

    /// <summary>The address to install the app on repositories at.</summary>
    public string InstallAddress => $"{ServerAddress}/{(ServerAddress == PUBLIC_SERVER ? "apps" : "github-apps")}/{Slug}/installations/new";

    /// <summary>Whether <paramref name="url" /> is an address on this server: the same scheme, host and port.</summary>
    public bool Serves(string url) =>
        Uri.Compare(new Uri(ServerAddress), new Uri(url), UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;
}
