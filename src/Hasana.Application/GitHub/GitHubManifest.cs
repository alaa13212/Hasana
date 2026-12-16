namespace Hasana.Application.GitHub;

/// <summary>The app's description, as JSON, and the address the browser posts it to.</summary>
public sealed record GitHubManifest(string PostAddress, string Manifest);
