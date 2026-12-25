namespace Hasana.Infrastructure.Appreciations;

/// <summary>The ids of a task and of a person its Appreciations thank.</summary>
internal readonly record struct ThankedPerson(long TaskId, long PersonId);
