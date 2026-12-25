namespace Hasana.Domain.Inbox;

/// <summary>How much a notice asks of its recipient, what asks most first.</summary>
public enum NoticeWeight
{
    /// <summary>A verdict, a decision or an answer to a question is asked of them.</summary>
    Answer,

    /// <summary>The task is assigned to them.</summary>
    Assignment,

    /// <summary>The task waits in the Intake of a team they lead or dispatch or are told for, or asks something of that team, or a Form of that team made it for nobody.</summary>
    Intake,

    /// <summary>Something they wait on moved.</summary>
    Awaited,

    /// <summary>They are mentioned.</summary>
    Mention,

    /// <summary>A team they lead or dispatch is mentioned.</summary>
    TeamMention,

    /// <summary>The task's Due date changed.</summary>
    DateChange,

    /// <summary>Anything else.</summary>
    Other,
}
