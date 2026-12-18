namespace Hasana.Application.Agents;

/// <summary>What an agent's My Tasks asks: a query of typed operators narrowing it, and the cursor of its next page.</summary>
public sealed record AgentMyTasksRequest(string? Query = null, string? Cursor = null);
