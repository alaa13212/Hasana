namespace Hasana.Infrastructure.Tasks;

/// <summary>Tasks, and with them their subtasks, that pass from one owning project to another.</summary>
internal readonly record struct HandOver(long FromProjectId, long ToProjectId, IReadOnlyList<long> TaskIds);
