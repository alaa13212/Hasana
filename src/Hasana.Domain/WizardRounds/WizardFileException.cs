namespace Hasana.Domain.WizardRounds;

/// <summary>Ends the reading of a file at the first <paramref name="problem" /> found in it.</summary>
internal sealed class WizardFileException(WizardProblem problem) : Exception(problem.ToString())
{
    public WizardProblem Problem { get; } = problem;
}
