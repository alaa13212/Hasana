using Hasana.Domain.Extensions;

namespace Hasana.Domain.Tasks;

/// <summary>A task's move from one status to another.</summary>
public readonly record struct StatusStep(WorkStatus Before, WorkStatus After)
{
    /// <summary>Whether the move completed the task, or reached it as a Milestone.</summary>
    public bool IsCompletion => !Before.IsReached() && After.IsReached();
}
