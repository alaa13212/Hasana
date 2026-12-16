namespace Hasana.Domain.Reviews;

/// <summary>What a round of a Decision request asks: the question, its context, the options with their trade-offs, the decider or unrouted team and the date wanted.</summary>
public sealed record DecisionTerms(string Question, string Context, IReadOnlyList<DecisionOptionTerms> Options, long? DeciderId, DateOnly AnswerBy, long? TeamId = null, int AnswerWorkingDays = 0);
