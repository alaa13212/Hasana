namespace Hasana.Application.Refusals;

/// <summary>Why something cannot be asked of people, and the <paramref name="Names" /> of those it cannot be asked of, at least one.</summary>
public sealed record PeopleRefusal(Refusal Reason, IReadOnlyList<string> Names);
