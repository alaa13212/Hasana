namespace Hasana.Application.Agents;

/// <summary>What an agent moving a subtask asks: the subtask, its section and its place there.</summary>
/// <param name="SectionId">The section among the parent's subtasks it goes to; none for no section.</param>
/// <param name="AfterSubtaskId">The subtask it goes after; none puts it last, or first with <paramref name="IsAtStart" />.</param>
public sealed record AgentSubtaskMove(long SubtaskId, long? SectionId = null, long? AfterSubtaskId = null, bool IsAtStart = false);
