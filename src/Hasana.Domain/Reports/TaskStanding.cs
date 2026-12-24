using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Reports;

/// <summary>Who a task was with and how it stood between two entries of its Activity history; <paramref name="TeamId" /> is null while it was with no team.</summary>
public readonly record struct TaskStanding(long? TeamId, bool HasAssignee, bool IsMilestone, WorkStatus Status)
{
    /// <summary>Whether the task waited in a team's Intake.</summary>
    public bool IsInIntake => TeamId is not null && !HasAssignee && !IsMilestone && !Status.IsClosed();

    /// <summary>Whether the time counts in Cycle time once it has started.</summary>
    public bool IsCounted => !Status.IsClosed() && !IsInIntake;

    /// <summary>How a task stood before the first of <paramref name="steps" />.</summary>
    public static TaskStanding Before(IReadOnlyList<TaskStep> steps)
    {
        TaskStep? moved = steps.Where(step => step.Kind == ActivityKind.StatusChanged).Cast<TaskStep?>().FirstOrDefault();
        ActivityKind? marked = steps.Where(step => step.Kind is ActivityKind.MilestoneMarked or ActivityKind.MilestoneUnmarked).Select(step => (ActivityKind?)step.Kind).FirstOrDefault();
        return new TaskStanding(TeamId: null, HasAssignee: false, marked == ActivityKind.MilestoneUnmarked, moved?.StatusBefore ?? WorkStatus.ToDo);
    }

    /// <summary>How the task stands after <paramref name="step" />.</summary>
    public TaskStanding After(TaskStep step) => step.Kind switch
    {
        ActivityKind.StatusChanged => this with { Status = step.StatusAfter },
        ActivityKind.MilestoneMarked => this with { TeamId = step.AssigneeTeamId ?? TeamId, IsMilestone = true },
        ActivityKind.MilestoneUnmarked => this with { IsMilestone = false },
        _ when step.IsPlacing => this with { TeamId = step.AssigneeTeamId, HasAssignee = step.PersonId is not null },
        _ => this,
    };
}
