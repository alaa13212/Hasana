using Hasana.Domain.Extensions;

namespace Hasana.Domain.Tasks;

/// <summary>A task's move from one status to another, and whether the task is a Milestone.</summary>
public readonly record struct StatusStep(WorkStatus Before, WorkStatus After, bool IsMilestone)
{
    /// <summary>Whether the move completed the task; false for a Milestone, which is reached instead.</summary>
    public bool IsCompletion => !IsMilestone && !Before.IsReached() && After.IsReached();
}
