using Hasana.Application.Refusals;
using Hasana.Domain.GitHub;

namespace Hasana.Infrastructure.GitHub;

/// <summary>One pull request's answer: what GitHub says of it, or why it could not be read.</summary>
internal sealed record PullRequestRead(PullRequestSnapshot? Snapshot, Refusal? Problem = null)
{
    /// <summary>Whether a request about the pull request got no answer from GitHub, or one that is no answer to it.</summary>
    public bool IsFromOutage { get; private init; }

    /// <summary>Whether GitHub did not answer, or not in a form Hasana can read, which says nothing of the pull request.</summary>
    public bool IsUnanswered => Problem == Refusal.GitHubUnreachable;

    /// <summary>The read of a pull request that a request about it, failing with <paramref name="problem" />, told nothing of.</summary>
    public static PullRequestRead OfFailedRequest(Refusal problem) => new(null, problem) { IsFromOutage = problem == Refusal.GitHubUnreachable };
}
