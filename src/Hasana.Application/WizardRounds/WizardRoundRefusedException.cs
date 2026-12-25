using System.Globalization;
using Hasana.Application.Refusals;
using Hasana.Domain.WizardRounds;

namespace Hasana.Application.WizardRounds;

/// <summary>A file refused as a Wizard round, for each of <paramref name="mistakes" />, at least one.</summary>
public sealed class WizardRoundRefusedException(IReadOnlyList<WizardProblem> mistakes) : RefusedException(Refusal.WrongWizardRound)
{
    /// <summary>The reason, and each mistake on a line of its own, with the number of its question.</summary>
    public override string Message => $"{base.Message} Nothing was added. Each mistake:\n{string.Join('\n', mistakes.Select(LineOf))}";

    private static string LineOf(WizardProblem mistake) =>
        mistake.QuestionNumber is { } number ? string.Create(CultureInfo.InvariantCulture, $"question {number}: {mistake.Kind}") : mistake.Kind.ToString();
}
