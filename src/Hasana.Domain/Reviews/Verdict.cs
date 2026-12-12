namespace Hasana.Domain.Reviews;

/// <summary>A reviewer's answer to a round of a review.</summary>
public enum Verdict
{
    Approve,

    RequestChanges,

    Reject,

    /// <summary>Words that decide nothing.</summary>
    Comment,
}
