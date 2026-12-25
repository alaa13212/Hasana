namespace Hasana.Domain.WizardRounds;

/// <summary>A question, or a follow-up of one, in an answers file.</summary>
public sealed record WizardReadAnswer(string Title, WizardAnswerState State)
{
    public string? Section { get; init; }

    public string? Question { get; init; }

    /// <summary>The answer as text; empty for an order or when there is none.</summary>
    public string Words { get; init; } = string.Empty;

    /// <summary>The options of a ranking, best first.</summary>
    public IReadOnlyList<string> Order { get; init; } = [];

    /// <summary>The matches played in a bracket, in order.</summary>
    public IReadOnlyList<WizardMatch> Matches { get; init; } = [];

    /// <summary>What a number counts.</summary>
    public string? Unit { get; init; }

    public string? Note { get; init; }

    /// <summary>Whether the person's Agent gave the answer.</summary>
    public bool IsByAgent { get; init; }

    public IReadOnlyList<WizardReadLine> Lines { get; init; } = [];

    public IReadOnlyList<WizardReadAnswer> FollowUps { get; init; } = [];
}
