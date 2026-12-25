// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>What a search found, by kind; a search of one kind fills that kind alone, 50 at a time.</summary>
public sealed record AgentSearchResults(
    AgentPage<AgentTaskRow> Tasks,
    AgentPage<AgentNamed> Projects,
    AgentPage<AgentNamed> Teams,
    AgentPage<AgentNamed> People,
    AgentPage<AgentRecordedDecision> RecordedDecisions,
    AgentPage<AgentGoal> Goals,
    AgentPage<AgentForm> Forms);
