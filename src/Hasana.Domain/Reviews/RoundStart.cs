using Hasana.Domain.GitHub;
using Hasana.Domain.Projects;

namespace Hasana.Domain.Reviews;

/// <summary>
///     How a round starts: who asks, when, whether earlier Approves still count on it, and whether it starts already ended.
/// </summary>
public readonly record struct RoundStart(long AuthorId, DateTimeOffset At, bool ShouldKeepApprovals, bool IsEnded = false, ReviewDue Due = default)
{
    /// <summary>Whether the agent of who asks started it for them.</summary>
    public bool IsByAgent { get; init; }

    /// <summary>Whether GitHub decides the round.</summary>
    public bool IsMirrored { get; init; }

    /// <summary>Whether the round is approved only once its pull request is merged.</summary>
    public bool ShouldRequireMerge { get; init; }

    /// <summary>Whether GitHub started the round.</summary>
    public bool IsStartedByGitHub { get; init; }

    /// <summary>The Author's words to the reviewers; null for none.</summary>
    public string? Note { get; init; }

    /// <summary>What GitHub says of the pull request as the round starts; null when it was not read.</summary>
    public PullRequestReading? Reading { get; init; }

    /// <summary>The same round decided by GitHub, under the merge rule of <paramref name="project" />.</summary>
    public RoundStart MirroredIn(Project project, PullRequestReading? reading) =>
        this with { IsMirrored = true, ShouldRequireMerge = project.ShouldRequireMerge, Reading = reading };
}
