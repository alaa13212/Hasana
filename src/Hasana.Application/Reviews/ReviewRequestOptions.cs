using Hasana.Application.People;

namespace Hasana.Application.Reviews;

/// <summary>Who the caller may name to review a task, and those among them the owning project requires.</summary>
public sealed record ReviewRequestOptions(IReadOnlyList<PersonSummary> Candidates, IReadOnlyList<PersonSummary> Required);
