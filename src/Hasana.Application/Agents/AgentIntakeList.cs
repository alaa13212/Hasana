namespace Hasana.Application.Agents;

/// <summary>The Intake of a team and of every team below it as an agent reads them, the team itself first.</summary>
public sealed record AgentIntakeList(IReadOnlyList<AgentIntakeTeam> Teams);
