namespace Hasana.Application.Agents;

/// <summary>What an agent updating a project's Overview text asks; <c>PreviousDescription</c> is the description <c>get_project</c> gave.</summary>
public sealed record AgentProjectUpdate(long ProjectId, string Description, string PreviousDescription);
