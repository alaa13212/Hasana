using Hasana.Domain.People;

namespace Hasana.Infrastructure.Workload;

/// <summary>The people of one group of a Workload: its team, and who has a row in it.</summary>
internal sealed record SeatedPeople(long TeamId, string TeamName, IReadOnlyList<Person> People);
