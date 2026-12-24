namespace Hasana.Application.Attachments;

/// <summary>
///     Where an attachment goes: on the task itself unless it is for a comment not posted yet, or names a deliverable or a Decision
///     request, whose current round it goes on. One that names a project is a Key resource of it, or goes on the Recorded decision of it
///     that it names, and names nothing else. One that names a Form is for answers to it the caller has not sent yet, and names nothing else.
/// </summary>
public sealed class AttachmentPlace
{
    public long TaskId { get; set; }

    public long? ProjectId { get; set; }

    /// <summary>The Recorded decision of <see cref="ProjectId" /> it goes on; null for a Key resource.</summary>
    public long? RecordedDecisionId { get; set; }

    /// <summary>Whether it goes on a comment the caller has not posted yet.</summary>
    public bool IsForComment { get; set; }

    /// <summary>The Form whose answers, not sent yet, it goes in.</summary>
    public long? FormId { get; set; }

    public long? DeliverableId { get; set; }

    public long? DecisionRequestId { get; set; }

    /// <summary>The number of the round on the caller's screen; a round that is no longer current is refused.</summary>
    public int? Round { get; set; }
}
