namespace Hasana.Infrastructure.MyWork;

/// <summary>A person who newly owes an answer on a task.</summary>
internal readonly record struct NewlyAsked(long PersonId, long TaskId);
