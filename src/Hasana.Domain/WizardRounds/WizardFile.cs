namespace Hasana.Domain.WizardRounds;

/// <summary>What a JSON file is to the Decision Wizard: a round, answers to one, or neither with the reason when it looks like a round.</summary>
public sealed record WizardFile(WizardRound? Round = null, WizardReading? Answers = null, WizardProblem? Problem = null)
{
    /// <summary>A file with nothing of the wizard's about it.</summary>
    public static readonly WizardFile NONE = new();
}
