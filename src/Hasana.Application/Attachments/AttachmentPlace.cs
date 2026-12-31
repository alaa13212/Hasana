using System.Text.Json.Serialization;

namespace Hasana.Application.Attachments;

/// <summary>
///     Where an attachment goes: on the task itself, handed over there as an Expected deliverable when it names one, unless it is for a comment or review request not sent yet, or names a deliverable or a Decision
///     request, whose current round it goes on. One that names a project, a Form, a Task template, a Private note, a goal or a project template goes there and names nothing else.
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

    /// <summary>Whether it goes on a deliverable of a review request the caller has not sent yet.</summary>
    public bool IsForReviewRequest { get; set; }

    /// <summary>Whether it waits on the task for the comment or review request it is for.</summary>
    public bool IsUnsentOnTask => IsForComment || IsForReviewRequest;

    /// <summary>The Form whose answers, not sent yet, it goes in.</summary>
    public long? FormId { get; set; }

    /// <summary>The Task template it goes on once the caller saves that with it.</summary>
    public long? TaskTemplateId { get; set; }

    /// <summary>The Private note of the caller it goes on.</summary>
    public long? PrivateNoteId { get; set; }

    /// <summary>The goal whose description it goes in as a Text picture.</summary>
    public long? GoalId { get; set; }

    /// <summary>The project template whose description, or the introduction of whose Form, it goes in as a Text picture.</summary>
    public long? ProjectTemplateId { get; set; }

    /// <summary>Whether it is a Text picture for the introduction of the Form or the description of a task of the Task template it names.</summary>
    public bool IsInText { get; set; }

    /// <summary>Whether it is added as a Text picture.</summary>
    public bool IsTextPicture => IsInText || (GoalId ?? ProjectTemplateId) is not null;

    /// <summary>Whether it goes on the task itself and not on a comment, a round or anything else.</summary>
    [JsonIgnore]
    public bool IsOnTaskItself => !IsUnsentOnTask && !IsInText && (ProjectId ?? RecordedDecisionId ?? FormId ?? TaskTemplateId ?? PrivateNoteId ?? GoalId ?? ProjectTemplateId ?? DeliverableId ?? DecisionRequestId) is null;

    public long? DeliverableId { get; set; }

    public long? DecisionRequestId { get; set; }

    /// <summary>The Expected deliverable of the task it is handed over as, while it goes on the task itself; null for none.</summary>
    public long? ExpectedDeliverableId { get; set; }

    /// <summary>The number of the round on the caller's screen; a round that is no longer current is refused.</summary>
    public int? Round { get; set; }
}
