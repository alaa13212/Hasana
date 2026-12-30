using Hasana.Application.Sections;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What a project's List, Board, Timeline or Calendar view adds to the project: the caller's right to change it and pin, the query, the completion filter and window it used, its sections, what their tasks wait on, and the workspace's today.</summary>
public sealed record ProjectViewFacts(bool CanEdit, bool IsPinned, ProjectQuery Query, TaskFilter Filter, int WindowDays, IReadOnlyList<SectionView> Sections, ProjectDependencies Dependencies, DateOnly Today) : ProjectReaderFactsBase
{
    /// <summary>The Backlog completion window; null where neither the view nor the query uses a window.</summary>
    public int? OwnWindowDays { get; init; }
}
