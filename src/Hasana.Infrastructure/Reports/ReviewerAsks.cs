using Hasana.Domain.People;
using Hasana.Domain.Reviews;

namespace Hasana.Infrastructure.Reports;

/// <summary>The asks a reviewer table counts, and the people who are no Former members in it unless deactivated.</summary>
internal readonly record struct ReviewerAsks(IQueryable<RoundAsk> Asks, IQueryable<Person> People);
