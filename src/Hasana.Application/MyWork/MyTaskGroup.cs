using Hasana.Domain.Tasks;

namespace Hasana.Application.MyWork;

/// <summary>
///     A group of a person's My Tasks: Recently assigned, which has no section, or one of their own sections with its name. It holds the tasks that are their
///     move, those that wait on others and those completed in the last 7 days, and names the folds they left open.
/// </summary>
public sealed record MyTaskGroup(
    long? SectionId,
    string? Name,
    IReadOnlyList<MyTaskRow> YourMove,
    IReadOnlyList<MyTaskRow> WaitingOnOthers,
    IReadOnlyList<MyTaskRow> CompletedThisWeek,
    IReadOnlyList<MyTaskFoldKind> OpenFolds)
{
    /// <summary>The group <paramref name="section" /> is, or Recently assigned for null, holding what <paramref name="readout" /> read.</summary>
    public static MyTaskGroup From(MyTaskSection? section, MyTaskGroupReadout readout) =>
        new(section?.Id, section?.Name, readout.YourMove, readout.WaitingOnOthers, readout.CompletedThisWeek, readout.OpenFolds);
}
