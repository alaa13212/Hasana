namespace Hasana.Domain.WizardRounds;

/// <summary>What an answers file says, whoever wrote it.</summary>
public sealed record WizardReading(string? Title, IReadOnlyList<WizardReadAnswer> Answers)
{
    public int Total => Answers.Count;

    /// <summary>How many questions are answered whole.</summary>
    public int Answered => Answers.Count(IsWhole);

    private static bool IsWhole(WizardReadAnswer answer) => answer.State switch
    {
        WizardAnswerState.Open => false,
        WizardAnswerState.Table => answer.Lines.All(line => line.Words.Length > 0),
        _ => answer.FollowUps.All(IsWhole),
    };
}
