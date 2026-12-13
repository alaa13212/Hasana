using Hasana.Domain.Teams;

namespace Hasana.Application.Agents;

/// <summary>A team the person belongs to, and their role in it.</summary>
public sealed record AgentProfileTeam(long Id, string Name, TeamRole Role);
