namespace Hasana.Domain.Reviews;

/// <summary>Why a verdict is not taken.</summary>
public enum VerdictDenial
{
    NotAReviewer,

    /// <summary>The round was followed by another, or ended by a status set by hand.</summary>
    RoundOver,

    /// <summary>The reviewer already approved, requested changes or rejected in this round.</summary>
    AlreadyAnswered,

    /// <summary>An Approve of a round whose attachments changed after the reviewer read them.</summary>
    AttachmentsChanged,

    /// <summary>A project rule requires this reviewer, so they cannot decline.</summary>
    RequiredReviewerCannotDecline,

    /// <summary>The person handed to is already reviewing this deliverable.</summary>
    AlreadyReviewer,

    /// <summary>The Author of the round cannot be handed the review.</summary>
    AuthorCannotReview,

    /// <summary>The Review type the deliverable was asked with leaves Reject out.</summary>
    RejectNotOffered,
}
