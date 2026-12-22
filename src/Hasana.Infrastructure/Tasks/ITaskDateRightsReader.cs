using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Reads which of a project's tasks the caller may change the dates of.</summary>
internal interface ITaskDateRightsReader
{
    /// <summary>What the caller may do to the dates of each open task with a Due date among <paramref name="tasks" />, which they may read, in the project with <paramref name="projectId" />.</summary>
    Task<IReadOnlyList<TaskDateRights>> ReadAsync(IQueryable<TaskItem> tasks, long projectId, CancellationToken cancellationToken);
}
