using Hasana.Application.Refusals;

namespace Hasana.Application.Agents;

/// <summary>What an agent reads, as its person may read it; on the server only.</summary>
public interface IAgentReader
{
    /// <summary>A task with a page of its comments and one of its subtasks; refuses with <see cref="Refusal.UnknownTask" /> unless the person may read it, and with <see cref="Refusal.InvalidAgentPage" />.</summary>
    Task<AgentTask> GetTaskAsync(AgentTaskRequest request, CancellationToken cancellationToken);

    /// <summary>
    ///     A project with its Overview text and Status updates, and the one with <paramref name="statusUpdateId" /> in full if named; refuses with
    ///     <see cref="Refusal.UnknownProject" /> unless the person may read it, and with <see cref="Refusal.UnknownStatusUpdate" /> when the named update is not one of the project's.
    /// </summary>
    Task<AgentProject> GetProjectAsync(long projectId, long? statusUpdateId, CancellationToken cancellationToken);

    /// <summary>Finds as <see cref="Search.ISearchService.SearchAsync" /> does, for the query of a search link or typed words; refuses with <see cref="Refusal.UnknownForm" /> a typed Form that is gone or that the person may not see named.</summary>
    Task<AgentSearchResults> SearchAsync(AgentSearchRequest request, CancellationToken cancellationToken);

    /// <summary>Lists, 50 at a time, tasks by a search query, refused as <see cref="SearchAsync" /> does, or those of a project and a section; refuses with <see cref="Refusal.AgentListNeedsProjectOrQuery" />.</summary>
    Task<AgentPage<AgentTaskRow>> ListTasksAsync(AgentTaskListRequest request, CancellationToken cancellationToken);

    /// <summary>The person's My Tasks, their move first, then what waits on others, then what they completed this week, narrowed by a query refused as <see cref="SearchAsync" /> does.</summary>
    Task<AgentPage<AgentTaskRow>> ListMyTasksAsync(AgentMyTasksRequest request, CancellationToken cancellationToken);
}
