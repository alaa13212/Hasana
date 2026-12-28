using Hasana.Application.Refusals;
using Hasana.Domain.GitHub;

namespace Hasana.Infrastructure.GitHub;

/// <summary>One pull request's answer: what GitHub says of it, or why it could not be read.</summary>
internal sealed record PullRequestRead(PullRequestSnapshot? Snapshot, Refusal? Problem = null)
{
    /// <summary>Whether GitHub answered the query that asked about the pull request, even when nothing can be read from the answer.</summary>
    public bool IsQueryAnswered { get; init; }

    /// <summary>Whether GitHub did not answer, or not in a form Hasana can read, which says nothing of the pull request.</summary>
    public bool IsUnanswered => Problem == Refusal.GitHubUnreachable;
}
