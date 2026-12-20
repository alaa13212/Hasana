namespace Hasana.Domain.Projects;

/// <summary>What an entry in a Recorded decision's history records.</summary>
public enum RecordedDecisionChangeKind
{
    /// <summary>The decision was recorded.</summary>
    Recorded,

    /// <summary>What, why, who decided, the date decided or the linked tasks changed.</summary>
    Edited,

    Withdrawn,

    Reinstated,

    AttachmentAdded,

    AttachmentRemoved,

    /// <summary>A workspace admin restored an attachment taken off.</summary>
    AttachmentRestored,
}
