namespace Hasana.Domain.DailyChecks;

/// <summary>What has the report of a Daily check mention a member of the channel.</summary>
[Flags]
public enum MentionReason
{
    None = 0,

    /// <summary>They posted nothing in the channel that day.</summary>
    NoDailyUpdate = 1,

    /// <summary>No open task of theirs is due that day or later, or under a Due date pause.</summary>
    NoFutureDue = 2,

    /// <summary>An open task of theirs is past its Due date.</summary>
    Overdue = 4,
}
