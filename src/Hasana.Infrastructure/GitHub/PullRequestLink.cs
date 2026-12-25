using Hasana.Domain.GitHub;

namespace Hasana.Infrastructure.GitHub;

/// <summary>The pull request an address typed names, and the address of its page.</summary>
internal sealed record PullRequestLink(PullRequestAddress Address, string Url);
