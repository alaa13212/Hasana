namespace Hasana.Domain.Reviews;

/// <summary>An ask handed over or routed by <paramref name="From" /> to <paramref name="To" />, how it ended for the first and when.</summary>
public readonly record struct AskPassing(Askee From, Askee To, AskEnding Ending, AskMoment Moment)
{
    /// <summary>Whether an answer is waited for from <see cref="To" /> once they have it.</summary>
    public bool IsAwaited { get; init; }
}
