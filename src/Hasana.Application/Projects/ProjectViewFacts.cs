using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What a project's List, Board, Timeline or Calendar view adds to the project: the caller's right to change it and pin, the query, the completion filter chosen and the window used, its sections, what their tasks wait on, the workspace's today and what its Status updates say.</summary>
public sealed record ProjectViewFacts(bool CanEdit, bool IsPinned, ProjectQuery Query, TaskFilter Filter, int WindowDays, IReadOnlyList<SectionView> Sections, ProjectDependencies Dependencies, DateOnly Today, ProjectStatusReadout Status) : ProjectReaderFactsBase
{
    /// <summary>The Backlog completion window; null where neither the view nor the query uses a window.</summary>
    public int? OwnWindowDays { get; init; }

    /// <summary>How many tasks the project lists, whatever its filters hide; null where that was not counted.</summary>
    public TaskTotals? Totals { get; init; }

    /// <summary>What the tasks are ordered by.</summary>
    public TaskSort Sort { get; init; }

    /// <summary>The Custom fields on the project's list, in its order; none in a view that shows no fields.</summary>
    public IReadOnlyList<FieldColumn> Fields { get; init; } = [];

    /// <summary>The field the query groups the tasks by; null for none.</summary>
    public GroupField? GroupField { get; init; }
}
