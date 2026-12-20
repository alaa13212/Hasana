namespace Hasana.Application.Agents;

/// <summary>
///     What an agent commenting asks: the task or the Status update it is on, the comment as Markdown, and, on a task, its files and
///     links.
/// </summary>
public sealed record NewAgentComment(long? TaskId = null, string? Body = null, IReadOnlyList<AgentFile>? Files = null, IReadOnlyList<AgentLink>? Links = null, long? StatusUpdateId = null);
