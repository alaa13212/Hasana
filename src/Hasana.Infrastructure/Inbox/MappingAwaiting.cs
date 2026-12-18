namespace Hasana.Infrastructure.Inbox;

/// <summary>How many rows of the Asana project mapping await each signer, who caused them to, and whether that person is told too.</summary>
internal readonly record struct MappingAwaiting(long ActorId, IReadOnlyDictionary<long, int> RowsBySigner, bool ShouldIncludeActor);
