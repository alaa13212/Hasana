using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Tasks;

namespace Hasana.Infrastructure.Projects;

/// <summary>Whose subtasks to read, for whom: the project, the homes of the tasks it shows its reader and whether it shows only open ones.</summary>
internal sealed record SubtasksRequest(long ProjectId, IQueryable<TaskHome> Shown, bool IsOpenOnly, TaskRowsReader Reader)
{
    /// <summary>The ids of the tasks already read from the project's own list.</summary>
    public required IReadOnlySet<long> ListedIds { get; init; }

    /// <summary>The ids of the tasks the reader expanded on their own screen.</summary>
    public IReadOnlyCollection<long> OwnExpandedIds { get; init; } = [];

    /// <summary>The ids of the tasks the reader folded on their own screen.</summary>
    public IReadOnlyCollection<long> OwnFoldedIds { get; init; } = [];
}
