namespace Hasana.Infrastructure.Deletion;

/// <summary>A deleted task, and the task it is a subtask of.</summary>
internal sealed record DeletedTaskPlace(long Id, string Name, long? ParentId);
