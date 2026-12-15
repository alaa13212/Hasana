namespace Hasana.Infrastructure.Deletion;

/// <summary>A task, and the project that owns it.</summary>
internal readonly record struct TaskPlace(long TaskId, long ProjectId);
