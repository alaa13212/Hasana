namespace Hasana.Infrastructure.Reviews;

/// <summary>An Expected deliverable that was handed over or approved: the id of the person who handed it over, null when nobody did, and the ids of those not told of it.</summary>
internal readonly record struct ExpectedArrival(long? ById, IReadOnlyCollection<long> UntoldIds);
