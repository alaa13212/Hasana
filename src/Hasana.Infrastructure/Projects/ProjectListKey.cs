using Hasana.Infrastructure.Tasks;

namespace Hasana.Infrastructure.Projects;

/// <summary>What decides the list of the Delivery project with <paramref name="ProjectId" /> beside who reads it: whether it shows the open tasks alone, their order and the working day.</summary>
internal sealed record ProjectListKey(long ProjectId, bool IsOpenOnly, TaskSortOrder Order, DateOnly Today)
{
    /// <summary>Whether to read the Section progress and the task totals too.</summary>
    public bool ShouldReadProgress { get; init; }
}
