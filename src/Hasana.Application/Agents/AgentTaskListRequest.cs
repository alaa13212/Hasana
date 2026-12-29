using System.ComponentModel;

namespace Hasana.Application.Agents;

/// <summary>What an agent's list of tasks asks: a search query, or a project and optionally one of its sections, or both.</summary>
/// <param name="Query">The words, filter and scope as a search link's query holds them; none to list a project's tasks.</param>
/// <param name="SectionId">The section of the project to list.</param>
public sealed record AgentTaskListRequest(
    [property: Description("A query as search takes it; none to list what the project shows.")]
    string? Query = null,
    [property: Description("The project to list or search in. Needed without a query.")]
    long? ProjectId = null,
    [property: Description("One section of the project.")]
    long? SectionId = null,
    [property: Description("The nextCursor of the last page; none for the first.")]
    string? Cursor = null);
