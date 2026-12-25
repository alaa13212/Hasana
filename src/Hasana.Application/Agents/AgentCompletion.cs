namespace Hasana.Application.Agents;

/// <summary>What an agent completing or reopening tasks asks: Done or, when <paramref name="IsCompleted" /> is false, To do, for exactly one of <paramref name="TaskId" /> and <paramref name="TaskIds" />.</summary>
public sealed record AgentCompletion(bool IsCompleted, long? TaskId, IReadOnlyList<long>? TaskIds);
