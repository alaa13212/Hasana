namespace Hasana.Application.Projects;

/// <summary>
///     How a project stands on its Milestones: how many it owns and how many are reached, counting those the caller may not read, and its next open one by
///     date that the caller may read; <c>Next</c> is null when there is none.
/// </summary>
public sealed record MilestoneProgress(int Count, int ReachedCount, MilestoneView? Next)
{
    /// <summary>The progress of a project with no Milestones.</summary>
    public static MilestoneProgress None { get; } = new(0, 0, null);
}
