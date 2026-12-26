using Hasana.Application.Goals;

namespace Hasana.Application.Agents;

/// <summary>What an agent reads of a goal beside its page: its description as Markdown, its progress, what it is connected to and its Status updates.</summary>
public sealed record AgentGoalReadout(
    string Description,
    GoalProgress Progress,
    GoalConnections Connections,
    IReadOnlyList<AgentHiddenItems> HiddenItems,
    AgentGoalStatusUpdate? LatestStatusUpdate,
    IReadOnlyList<GoalStatusUpdateSummary> EarlierStatusUpdates,
    AgentGoalStatusUpdate? RequestedStatusUpdate);
