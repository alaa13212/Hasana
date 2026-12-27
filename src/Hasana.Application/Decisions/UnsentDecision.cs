using Hasana.Application.People;

namespace Hasana.Application.Decisions;

/// <summary>What shows of a decision being recorded beside its form.</summary>
/// <param name="Id">A negative number that sets it apart from the others being recorded.</param>
/// <param name="Deciders">Those the form names as who decided.</param>
public readonly record struct UnsentDecision(long Id, IReadOnlyList<PersonSummary> Deciders);
