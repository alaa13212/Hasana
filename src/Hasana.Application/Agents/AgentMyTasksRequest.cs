using System.ComponentModel;

namespace Hasana.Application.Agents;

/// <summary>What an agent's My Tasks asks: a query of typed operators narrowing it, and the cursor of its next page.</summary>
public sealed record AgentMyTasksRequest(
    [property: Description("Typed operators that narrow the tasks.")]
    string? Query = null,
    [property: Description("The nextCursor of the last page; none for the first.")]
    string? Cursor = null);
