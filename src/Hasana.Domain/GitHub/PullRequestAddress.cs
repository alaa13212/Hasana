namespace Hasana.Domain.GitHub;

/// <summary>Where a pull request is on its GitHub server.</summary>
public sealed record PullRequestAddress(string Owner, string Repository, int Number);
