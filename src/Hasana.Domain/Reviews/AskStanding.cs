namespace Hasana.Domain.Reviews;

/// <summary>Who a round waits for at a moment, and how the ask of anyone else ended.</summary>
public readonly record struct AskStanding(IReadOnlyCollection<Askee> Waited, AskMoment Moment, Func<Askee, AskEnd> EndOf);
