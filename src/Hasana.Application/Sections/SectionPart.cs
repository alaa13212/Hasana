namespace Hasana.Application.Sections;

/// <summary>Where a task of a project's section stands: each task is in exactly one part, in the order a section's bar shows them.</summary>
public enum SectionPart
{
    /// <summary>The Completed tasks.</summary>
    Completed,

    /// <summary>The open tasks a Work review holds, late ones left out.</summary>
    InReview,

    /// <summary>The open tasks that await a decision, late ones left out.</summary>
    AwaitingDecision,

    /// <summary>The open tasks past a Due date that is not paused, whatever their status.</summary>
    Late,

    /// <summary>Every other open task.</summary>
    OtherOpen,
}
