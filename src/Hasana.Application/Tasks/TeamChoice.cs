using Hasana.Application.People;

namespace Hasana.Application.Tasks;

/// <summary>A team a task can be assigned to, with the people of it who can be named.</summary>
public sealed record TeamChoice(long Id, string Name, IReadOnlyList<PersonSummary> People);
