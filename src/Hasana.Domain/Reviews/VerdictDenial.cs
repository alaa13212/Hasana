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
}
