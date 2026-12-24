using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Projects;

/// <summary>A project's List, Board, Timeline or Calendar view: the tasks its completion filter shows, no-section group first, the window it used, and whether the caller pinned it.</summary>
/// <param name="CanEdit">Whether the caller works on the owning team's projects, and so changes the project, its dates among them, and expands subtasks for everyone.</param>
/// <param name="Since">The date completed work counted from; null when <paramref name="WindowDays" /> back from now was used.</param>
public sealed record ProjectDetail(
    long Id,
    string Name,
    ProjectKind Kind,
    ItemVisibility Visibility,
    long TeamId,
    string TeamName,
    bool CanEdit,
    TaskFilter Filter,
    int WindowDays,
    DateOnly? Since,
    IReadOnlyList<SectionView> Sections,
    bool IsPinned = false,
    TaskSort Sort = TaskSort.Position,
    bool IsSortDescending = false)
{
    /// <summary>Whether the project is completed.</summary>
    public bool IsCompleted { get; init; }

    /// <summary>Whether the project is archived.</summary>
    public bool IsArchived { get; init; }

    /// <summary>The start date and Target finish of a Delivery project.</summary>
    public ProjectDates Dates { get; init; } = ProjectDates.None;

    /// <summary>What the caller may do to the dates of the open tasks of the project shown, expanded subtasks among them; empty unless the query asks.</summary>
    public IReadOnlyList<TaskDateRights> DateRights { get; init; } = [];

    /// <summary>The tasks shown that have subtasks to expand, with the subtasks of those expanded; empty unless the query asks.</summary>
    public IReadOnlyList<ParentTask> Parents { get; init; } = [];

    /// <summary>By the id of each task the project lists that is a subtask, the name of its parent; one whose parent the caller may not read is left out, and all are unless the query asks.</summary>
    public IReadOnlyDictionary<long, string> ParentNames { get; init; } = new Dictionary<long, string>();

    /// <summary>What the tasks shown wait on; none unless the query asks for it.</summary>
    public ProjectDependencies Dependencies { get; init; } = ProjectDependencies.None;

    /// <summary>The view of <paramref name="project" />, whose team is loaded, as <paramref name="facts" /> shape it on the day they hold.</summary>
    public static ProjectDetail From(Project project, ProjectViewFacts facts) =>
        new(project.Id, project.Name, project.Kind, project.Visibility, project.TeamId, project.Team.Name, facts.CanEdit, facts.Filter, facts.WindowDays, facts.Query.Since, facts.Sections,
            facts.IsPinned, facts.Query.Sort, facts.Query.IsSortDescending)
        {
            IsCompleted = project.IsCompleted,
            IsArchived = project.IsArchived,
            Dates = ProjectDates.From(project, facts.Today),
            DateRights = facts.DateRights,
            Parents = facts.Parents,
            ParentNames = facts.ParentNames,
            Dependencies = facts.Dependencies,
        };
}
