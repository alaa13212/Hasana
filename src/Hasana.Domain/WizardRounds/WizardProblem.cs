namespace Hasana.Domain.WizardRounds;

/// <summary>Why a file that looks like a Wizard round is not one, and the question it is about, counted from 1; null for the file as a whole.</summary>
public sealed record WizardProblem(WizardProblemKind Kind, int? QuestionNumber = null);
