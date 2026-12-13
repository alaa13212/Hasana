using Hasana.Domain.Agents;

namespace Hasana.Application.Agents;

/// <summary>Whom an access token acts for.</summary>
public readonly record struct AgentIdentity(long PersonId, AgentAccess Access);
