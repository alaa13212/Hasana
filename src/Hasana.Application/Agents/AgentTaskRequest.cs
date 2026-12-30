namespace Hasana.Application.Agents;

/// <summary>What an agent reading a task asks: the task, and the cursors of the next pages of its comments and subtasks, none for the first.</summary>
public readonly record struct AgentTaskRequest(long TaskId, string? CommentsCursor, string? SubtasksCursor);
