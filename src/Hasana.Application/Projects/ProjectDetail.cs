using Hasana.Application.Filtering;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Projects;

/// <summary>A project's List, Board, Timeline or Calendar view: the tasks its filters show, no-section group first, the window it used, and whether the caller pinned it.</summary>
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
    TaskSort Sort = TaskSort.Position) : ProjectReaderFactsBase, INamed
{
    /// <summary>Whether the filter builder's conditions ask for completed tasks, which then show though <see cref="Filter" /> may hide them.</summary>
    public bool IsCompletedAsked { get; init; }

    /// <summary>Whether the project is completed.</summary>
    public bool IsCompleted { get; init; }

    /// <summary>Whether the project is archived.</summary>
    public bool IsArchived { get; init; }

    /// <summary>What the project's Status updates say of it.</summary>
    public ProjectStatusReadout Status { get; init; }

    /// <summary>The start date and Target finish of a Delivery project.</summary>
    public ProjectDates Dates { get; init; } = ProjectDates.None;

    /// <summary>The Backlog completion window, which the view uses when the query holds none; null where neither the view nor the query uses a window.</summary>
    public int? OwnWindowDays { get; init; }

    /// <summary>What the tasks shown wait on; none unless the query asks for it.</summary>
    public ProjectDependencies Dependencies { get; init; } = ProjectDependencies.None;

    /// <summary>How many tasks the project lists, whatever its filters hide; null where that was not counted.</summary>
    public TaskTotals? Totals { get; init; }

    /// <summary>The Custom fields on the project's list, in its order; none in a view that shows no fields.</summary>
    public IReadOnlyList<FieldColumn> Fields { get; init; } = [];

    /// <summary>The field the query groups the tasks by; null for none.</summary>
    public GroupField? GroupField { get; init; }

    /// <summary>The view of <paramref name="project" />, whose team is loaded, as <paramref name="facts" /> shape it on the day they hold.</summary>
    public static ProjectDetail From(Project project, ProjectViewFacts facts) =>
        new(project.Id, project.Name, project.Kind, project.Visibility, project.TeamId, project.Team.Name, facts.CanEdit, facts.Filter, facts.WindowDays, facts.Query.Since, facts.Sections,
            facts.IsPinned, facts.Sort)
        {
            IsCompletedAsked = AskedCompletion.IsOver(facts.Filter, facts.Query.Where),
            IsCompleted = project.IsCompleted,
            IsArchived = project.IsArchived,
            Status = facts.Status,
            Dates = ProjectDates.From(project, facts.Today),
            OwnWindowDays = facts.OwnWindowDays,
            CanAddOwn = facts.CanAddOwn,
            DateRights = facts.DateRights,
            Parents = facts.Parents,
            ParentNames = facts.ParentNames,
            Progress = facts.Progress,
            FoldedSectionIds = facts.FoldedSectionIds,
            Dependencies = facts.Dependencies,
            Fields = facts.Fields,
            Totals = facts.Totals,
            GroupField = facts.GroupField,
        };

    /// <summary>The view once <paramref name="edit" /> is made to the project.</summary>
    public ProjectDetail With(ProjectEditBase edit) => edit switch
    {
        ProjectEditBase.ToDates dates => this with { Dates = Dates.With(dates, IsCompleted) },
        ProjectEditBase.ToName renamed => this with { Name = renamed.Name },
        ProjectEditBase.ToTeam handed => this with { TeamId = handed.TeamId, TeamName = handed.TeamName },
        ProjectEditBase.ToStatus said => this with { Status = ProjectStatusReadout.Saying(said.Status), IsCompleted = false },
        _ => this,
    };

    /// <summary>The view of a project pinned, or not when not <paramref name="isPinned" />.</summary>
    public ProjectDetail Pinned(bool isPinned) => this with { IsPinned = isPinned };

    /// <summary>The view of a project archived, or not when not <paramref name="isArchived" />.</summary>
    public ProjectDetail Archived(bool isArchived) => this with { IsArchived = isArchived };

    /// <summary>The view of a completed project that is open again.</summary>
    public ProjectDetail Reopened() => this with { IsCompleted = false, Status = Status.Reopened() };

    /// <summary>The view with <paramref name="sections" /> in place of its own.</summary>
    public ProjectDetail Holding(IReadOnlyList<SectionView> sections) => this with { Sections = sections };

    /// <summary>The view with <paramref name="parents" /> in place of its tasks with subtasks to expand.</summary>
    public ProjectDetail Holding(IReadOnlyList<ParentTask> parents) => this with { Parents = parents };

    /// <summary>The view with <paramref name="dependencies" /> in place of its own.</summary>
    public ProjectDetail Holding(ProjectDependencies dependencies) => this with { Dependencies = dependencies };
}
