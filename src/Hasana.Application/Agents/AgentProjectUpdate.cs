namespace Hasana.Application.Agents;

/// <summary>
///     What an agent updating a project asks, each part left out to keep it: the Overview text, with <c>PreviousDescription</c> the
///     description <c>get_project</c> gave, and <c>OwnerId</c>, the Project owner, 0 for none.
/// </summary>
public sealed record AgentProjectUpdate(long ProjectId, string? Description = null, string? PreviousDescription = null, long? OwnerId = null);
