namespace Hasana.Application.Attachments;

/// <summary>
///     Where an attachment goes: on the task itself unless it is for a comment not posted yet, or names a deliverable or a Decision
///     request, whose current round it goes on.
/// </summary>
public sealed class AttachmentPlace
{
    public long TaskId { get; set; }

    /// <summary>Whether it goes on a comment the caller has not posted yet.</summary>
    public bool IsForComment { get; set; }

    public long? DeliverableId { get; set; }

    public long? DecisionRequestId { get; set; }

    /// <summary>The number of the round on the caller's screen; a round that is no longer current is refused.</summary>
    public int? Round { get; set; }
}
