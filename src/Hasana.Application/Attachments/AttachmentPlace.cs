namespace Hasana.Application.Attachments;

/// <summary>
///     Where an attachment goes: on the task itself unless it is for a comment not posted yet, or names a deliverable or a Decision
///     request, whose current round it goes on. One that names a project, a Form, a Task template or a Private note goes there and names nothing else.
/// </summary>
public sealed class AttachmentPlace
{
    public long TaskId { get; set; }

    /// <summary>The project it is a Key resource of, or whose Recorded decision it goes on.</summary>
    public long? ProjectId { get; set; }

    /// <summary>The Recorded decision of <see cref="ProjectId" /> it goes on; null for a Key resource.</summary>
    public long? RecordedDecisionId { get; set; }

    /// <summary>Whether it goes on a comment the caller has not posted yet.</summary>
    public bool IsForComment { get; set; }

    /// <summary>The Form whose answers, not sent yet, it goes in.</summary>
    public long? FormId { get; set; }

    /// <summary>The Task template it goes on once the caller saves that with it.</summary>
    public long? TaskTemplateId { get; set; }

    /// <summary>The Private note of the caller it goes on.</summary>
    public long? PrivateNoteId { get; set; }

    public long? DeliverableId { get; set; }

    public long? DecisionRequestId { get; set; }

    /// <summary>The number of the round on the caller's screen; a round that is no longer current is refused.</summary>
    public int? Round { get; set; }
}
