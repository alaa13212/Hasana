using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Decisions;

[RemoteService]
public interface IProjectDecisionsService
{
    /// <summary>
    ///     The Decisions of every task the project lists and of their subtasks, on the tasks the caller may read; refuses with
    ///     <see cref="Refusal.UnknownProject" />.
    /// </summary>
    Task<ProjectDecisions> GetAsync(ProjectDecisionsQuery query, CancellationToken cancellationToken);
}
