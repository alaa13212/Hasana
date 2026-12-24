namespace Hasana.Infrastructure.Selections;

/// <summary>A task and a tag, by their ids.</summary>
internal readonly record struct TaggedTask(long TaskId, long TagId);
