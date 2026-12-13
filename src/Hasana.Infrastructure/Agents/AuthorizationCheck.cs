using Hasana.Domain.Agents;

namespace Hasana.Infrastructure.Agents;

/// <summary>
///     A request whose client and return address are good; <paramref name="FaultAddress" /> takes the browser back to the
///     client with what else is wrong with it, and is null when nothing is.
/// </summary>
internal sealed record AuthorizationCheck(AgentClient Client, string ReturnAddress, string Resource, string? FaultAddress);
