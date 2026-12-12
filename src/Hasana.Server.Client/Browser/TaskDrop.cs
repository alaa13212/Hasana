namespace Hasana.Server.Client.Browser;

/// <summary>A task dropped in a list or on a board: the section it landed in (null for no section) and its place among the tasks shown there, counting from 1.</summary>
public readonly record struct TaskDrop(long TaskId, long? SectionId, int Position);
