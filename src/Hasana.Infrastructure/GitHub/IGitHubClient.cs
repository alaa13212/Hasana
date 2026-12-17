using Hasana.Domain.GitHub;

namespace Hasana.Infrastructure.GitHub;

/// <summary>The calls Hasana makes to a GitHub server; throws <see cref="GitHubException" /> when one does not succeed.</summary>
internal interface IGitHubClient
{
    /// <summary>The app GitHub created for the code of a manifest.</summary>
    Task<GitHubAppKeys> ConvertManifestAsync(string serverAddress, string code, CancellationToken cancellationToken);

    /// <summary>The name in GitHub addresses of the app whose keys these are.</summary>
    Task<string> ReadSlugAsync(GitHubCredentials credentials, CancellationToken cancellationToken);

    /// <summary>Reads pull requests, several of one installation in one query.</summary>
    Task<IReadOnlyDictionary<PullRequestAddress, PullRequestRead>> ReadAsync(GitHubCredentials credentials, IReadOnlyCollection<PullRequestAddress> addresses, CancellationToken cancellationToken);
}
