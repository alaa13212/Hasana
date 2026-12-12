namespace Hasana.Infrastructure.Tasks;

/// <summary>A task's subtask section, or its subtasks in no section when <see cref="SectionId" /> is null.</summary>
internal readonly record struct SubtaskSectionKey(long ParentId, long? SectionId);
