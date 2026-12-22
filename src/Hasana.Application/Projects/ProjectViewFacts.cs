using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What a project's List, Board or Timeline view adds to the project: the caller's right to change it and pin, the query, the completion filter and window it used, its sections, and the workspace's today.</summary>
public sealed record ProjectViewFacts(bool CanEdit, bool IsPinned, ProjectQuery Query, TaskFilter Filter, int WindowDays, IReadOnlyList<SectionView> Sections, DateOnly Today)
{
    /// <summary>What the caller may do to the dates of the open tasks shown that have a Due date; empty unless the query asks.</summary>
    public IReadOnlyList<TaskDateRights> DateRights { get; init; } = [];
}
