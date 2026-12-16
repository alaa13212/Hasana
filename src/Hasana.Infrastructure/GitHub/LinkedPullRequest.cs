using Hasana.Domain.GitHub;

namespace Hasana.Infrastructure.GitHub;

/// <summary>A pull request about to be linked, with what GitHub says of it.</summary>
internal sealed record LinkedPullRequest(PullRequestAddress Address, string Url, PullRequestSnapshot Snapshot);
