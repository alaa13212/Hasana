namespace Hasana.Domain.Reviews;

/// <summary>Why a deliverable's link or pull request address does not suit its kind.</summary>
public enum KindDenial
{
    MissingLink,

    NotAWebAddress,

    OtherHost,

    MissingPullRequest,

    /// <summary>A link was given where the kind carries none.</summary>
    LinkNotCarried,

    /// <summary>A pull request address was given where the kind carries none.</summary>
    PullRequestNotCarried,
}
