using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What a project's List, Board, Timeline or Calendar view adds to the project: the caller's right to change it and pin, the query, the completion filter and window it used, its sections, what their tasks wait on, and the workspace's today.</summary>
public sealed record ProjectViewFacts(bool CanEdit, bool IsPinned, ProjectQuery Query, TaskFilter Filter, int WindowDays, IReadOnlyList<SectionView> Sections, ProjectDependencies Dependencies, DateOnly Today)
{
    /// <summary>What the caller may do to the dates of the open tasks of the project shown, expanded subtasks among them; empty unless the query asks.</summary>
    public IReadOnlyList<TaskDateRights> DateRights { get; init; } = [];

    /// <summary>The tasks shown that have subtasks to expand, with the subtasks of those expanded; empty unless the query asks.</summary>
    public IReadOnlyList<ParentTask> Parents { get; init; } = [];

    /// <summary>By the id of each task the project lists that is a subtask, the name of its parent; one whose parent the caller may not read is left out, and all are unless the query asks.</summary>
    public IReadOnlyDictionary<long, string> ParentNames { get; init; } = new Dictionary<long, string>();
}
