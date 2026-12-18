namespace Hasana.Application.Agents;

/// <summary>What an agent commenting asks: the task, the comment as Markdown and its files and links.</summary>
public sealed record NewAgentComment(long TaskId, string? Body = null, IReadOnlyList<AgentFile>? Files = null, IReadOnlyList<AgentLink>? Links = null);
