using Hasana.Domain.Agents;

namespace Hasana.Application.Agents;

/// <summary>An approval a person made that still needs the sign-in provider, kept in their browser until it answers.</summary>
public sealed record AgentApproval(long PersonId, AuthorizationQuery Request, AgentAccess Access);
