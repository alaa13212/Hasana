namespace Hasana.Domain.Reviews;

/// <summary>What GitHub's state of a pull request brings its round to, at <paramref name="At" /> by GitHub's time or null while it waits, and whether by a merge.</summary>
public sealed record MirroredDecision(ReviewOutcome Outcome, DateTimeOffset? At, bool IsByMerge = false)
{
    public static readonly MirroredDecision PENDING = new(ReviewOutcome.Pending, null);
}
