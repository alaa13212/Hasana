using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Tasks;

namespace Hasana.Infrastructure.Projects;

/// <summary>The homes a project's list shows, their order and the working day they are read on.</summary>
internal sealed record ProjectListSource(Project Project, IQueryable<TaskHome> Homes, TaskSortOrder Order, DateOnly Today)
{
    /// <summary>Whether to read the Section progress and the task totals too.</summary>
    public bool ShouldReadProgress { get; init; }
}
