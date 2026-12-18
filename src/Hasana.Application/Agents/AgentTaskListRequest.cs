namespace Hasana.Application.Agents;

/// <summary>What an agent's list of tasks asks: a search query, or a project and optionally one of its sections, or both.</summary>
/// <param name="Query">The words, filter and scope as a search link's query holds them; none to list a project's tasks.</param>
/// <param name="SectionId">The section of the project to list.</param>
public sealed record AgentTaskListRequest(string? Query = null, long? ProjectId = null, long? SectionId = null, string? Cursor = null);
