using Hasana.Domain.Reviews;

namespace Hasana.Application.Drafts;

/// <summary>The task, project, goal or Form a draft belongs to, as the caller may read it.</summary>
/// <param name="PartName">The title of the Status update the draft is about; empty for none.</param>
/// <param name="IsTaskClosed">Whether the draft comments on a task that is closed now.</param>
public readonly record struct DraftItem(string Name, string PartName, long? TaskId, long? ProjectId, bool IsTaskClosed)
{
    /// <summary>What heads the Deliverable the draft is about, when that tells it from others; null for none.</summary>
    public DeliverableHeading? Deliverable { get; init; }
}
