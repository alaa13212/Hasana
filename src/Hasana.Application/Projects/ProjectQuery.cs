using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What opening a project's List view asks: the project and the filter, or null for the project's default.</summary>
public sealed class ProjectQuery
{
    public long ProjectId { get; set; }

    public TaskFilter? Filter { get; set; }
}
