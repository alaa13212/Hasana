namespace Hasana.Domain.Inbox;

/// <summary>The text of a task that mentions the recipient of a notice, or their team.</summary>
public enum MentionPlace
{
    Comment,
    Description,

    /// <summary>The words of a Verdict.</summary>
    Verdict,

    /// <summary>The context of a Decision request, or the words of its decider.</summary>
    Decision,
}
