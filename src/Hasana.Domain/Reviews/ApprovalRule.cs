namespace Hasana.Domain.Reviews;

/// <summary>How many of a review's reviewers must Approve.</summary>
public enum ApprovalRule
{
    All,

    AnyOne,

    /// <summary>A number the Author names.</summary>
    AtLeast,
}
