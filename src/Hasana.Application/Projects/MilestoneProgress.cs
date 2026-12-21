using Hasana.Domain.Tasks;

namespace Hasana.Application.Projects;

/// <summary>
///     How a project stands on its Milestones: how many it owns that the caller may read, how many of those are reached, and the next open one of those by date;
///     <c>Next</c> is null when there is none.
/// </summary>
public sealed record MilestoneProgress(int Count, int ReachedCount, MilestoneView? Next)
{
    /// <summary>The progress of a project with no Milestones.</summary>
    public static MilestoneProgress None { get; } = new(0, 0, null);

    /// <summary>The progress <paramref name="readout" /> counts on <paramref name="today" />.</summary>
    public static MilestoneProgress From(MilestoneReadout readout, DateOnly today) =>
        new(readout.Count, readout.ReachedCount, readout.Next is null ? null : MilestoneView.From(readout.Next, today));
}

/// <summary>What is read of a project's Milestones for its progress: how many there are, how many are reached and the next open one, if any.</summary>
public readonly record struct MilestoneReadout(int Count, int ReachedCount, TaskItem? Next);
