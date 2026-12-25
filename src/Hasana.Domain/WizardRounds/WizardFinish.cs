namespace Hasana.Domain.WizardRounds;

/// <summary>What an answers file is written from: the round, one person's answers to it, and the round's file as text.</summary>
public sealed record WizardFinish(WizardRound Round, WizardReplies Replies, string Source)
{
    public required long PersonId { get; init; }

    public required string PersonName { get; init; }

    /// <summary>Whether the person's Agent finished for them.</summary>
    public bool IsByAgent { get; init; }

    /// <summary>When the person finished.</summary>
    public required DateTimeOffset At { get; init; }
}
