namespace Hasana.Application.Tasks;

/// <summary>What marking a task a Milestone, or making a Milestone an ordinary task again, asks.</summary>
public sealed class MilestoneForm
{
    public long TaskId { get; set; }

    /// <summary>Whether the task is to be a Milestone.</summary>
    public bool IsMilestone { get; set; }
}
