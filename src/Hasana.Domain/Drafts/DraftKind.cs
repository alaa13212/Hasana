namespace Hasana.Domain.Drafts;

/// <summary>What a <see cref="Draft" /> is the start of.</summary>
public enum DraftKind
{
    /// <summary>A comment on a task.</summary>
    Comment,

    /// <summary>A Status update of a project.</summary>
    StatusUpdate,

    /// <summary>A Status update of a goal.</summary>
    GoalStatusUpdate,

    /// <summary>A comment on a Status update of a project.</summary>
    StatusUpdateComment,

    /// <summary>The words of a Verdict on a deliverable.</summary>
    Verdict,

    /// <summary>The answers to a Form.</summary>
    Form,
}
