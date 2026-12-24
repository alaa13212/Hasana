namespace Hasana.Domain.WizardRounds;

/// <summary>A question, or a follow-up of one, in an answers file.</summary>
public sealed record WizardReadAnswer(string Title, WizardAnswerState State)
{
    public string? Section { get; init; }

    public string? Question { get; init; }

    /// <summary>The answer as text; empty when there is none.</summary>
    public string Words { get; init; } = string.Empty;

    /// <summary>What a number counts.</summary>
    public string? Unit { get; init; }

    public string? Note { get; init; }

    public IReadOnlyList<WizardReadLine> Lines { get; init; } = [];

    public IReadOnlyList<WizardReadAnswer> FollowUps { get; init; } = [];
}
