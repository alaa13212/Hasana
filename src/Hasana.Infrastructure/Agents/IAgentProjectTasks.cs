using Hasana.Application.Agents;
using Hasana.Application.Refusals;
using Hasana.Application.Search;

namespace Hasana.Infrastructure.Agents;

/// <summary>The tasks of a project as its List shows them to an agent's person.</summary>
internal interface IAgentProjectTasks
{
    /// <summary>
    ///     The page of the tasks the project's List shows with its default completion filter, in the order it shows them, each with its section, assignee and due date,
    ///     cut by the database; refuses with <see cref="Refusal.UnknownProject" /> and <see cref="Refusal.UnknownSection" />.
    /// </summary>
    Task<AgentPage<AgentTaskRow>> ListAsync(ProjectTaskPage page, CancellationToken cancellationToken);

    /// <summary>The rows of <paramref name="found" />, with the section, assignee and due date where the person may read them.</summary>
    Task<List<AgentTaskRow>> ShowAsync(IReadOnlyList<TaskResult> found, CancellationToken cancellationToken);
}
