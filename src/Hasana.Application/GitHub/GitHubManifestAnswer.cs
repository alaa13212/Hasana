namespace Hasana.Application.GitHub;

/// <summary>What GitHub sends the browser back with after creating the app.</summary>
public sealed class GitHubManifestAnswer
{
    public string Code { get; set; } = string.Empty;

    public string State { get; set; } = string.Empty;
}
