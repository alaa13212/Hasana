namespace Hasana.Domain.WizardRounds;

/// <summary>Why a file is not a Wizard round, and the question it is about, counted from 1; null for the file as a whole.</summary>
public sealed record WizardProblem(WizardProblemKind Kind, int? QuestionNumber = null);
