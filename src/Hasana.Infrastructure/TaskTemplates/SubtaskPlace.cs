using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>A place among the subtasks of a task whose Homes, and the tasks above it with theirs, are loaded.</summary>
internal readonly record struct SubtaskPlace(TaskItem Parent, int Position);
