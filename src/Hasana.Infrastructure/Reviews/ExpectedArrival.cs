using Hasana.Domain.People;

namespace Hasana.Infrastructure.Reviews;

/// <summary>An Expected deliverable that was handed over or approved: who handed it over, and the ids of those not told of it.</summary>
internal readonly record struct ExpectedArrival(Maker By, IReadOnlyCollection<long> UntoldIds);
