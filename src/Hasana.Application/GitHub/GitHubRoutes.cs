namespace Hasana.Application.GitHub;

/// <summary>The addresses GitHub calls or sends the browser to.</summary>
public static class GitHubRoutes
{
    /// <summary>Where the app's webhooks are delivered.</summary>
    public const string WEBHOOKS = "/github/webhooks";

    /// <summary>The page where a workspace admin connects GitHub, which GitHub sends the browser back to.</summary>
    public const string SETTINGS_PAGE = "/admin/github";
}
