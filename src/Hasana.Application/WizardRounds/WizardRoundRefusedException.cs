using Hasana.Application.Refusals;
using Hasana.Domain.WizardRounds;

namespace Hasana.Application.WizardRounds;

/// <summary>A file refused as a Wizard round, for each of <paramref name="mistakes" />, at least one.</summary>
public sealed class WizardRoundRefusedException(IReadOnlyList<WizardProblem> mistakes) : RefusedException(Refusal.WrongWizardRound)
{
    /// <summary>What is wrong with the file, in the order of its questions.</summary>
    public IReadOnlyList<WizardProblem> Mistakes { get; } = mistakes;
}
