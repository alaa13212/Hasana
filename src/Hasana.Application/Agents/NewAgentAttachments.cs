namespace Hasana.Application.Agents;

/// <summary>What an agent attaching to a task or a waiting review round asks.</summary>
/// <param name="DeliverableId">The deliverable whose waiting round gets them; none for the task itself.</param>
/// <param name="Round">The number of the round, as <c>get_task</c> shows it, for a deliverable.</param>
public sealed record NewAgentAttachments(long TaskId, long? DeliverableId = null, int? Round = null, IReadOnlyList<AgentFile>? Files = null, IReadOnlyList<AgentLink>? Links = null);
