using Hasana.Application.Sections;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What a project's List, Board or Timeline view adds to the project: the caller's right to change it and pin, the query, the completion filter and window it used, its sections, the ids of the tasks in conflict, and the workspace's today.</summary>
public sealed record ProjectViewFacts(bool CanEdit, bool IsPinned, ProjectQuery Query, TaskFilter Filter, int WindowDays, IReadOnlyList<SectionView> Sections, IReadOnlyList<long> TaskIdsInConflict, DateOnly Today);
