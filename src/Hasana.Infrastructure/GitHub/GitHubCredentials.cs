namespace Hasana.Infrastructure.GitHub;

/// <summary>What Hasana signs in to a GitHub server with as the app.</summary>
internal sealed record GitHubCredentials(string ServerAddress, long AppId, string PrivateKey);
