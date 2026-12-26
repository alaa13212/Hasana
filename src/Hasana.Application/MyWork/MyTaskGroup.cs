using System.Text.Json.Serialization;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Application.MyWork;

/// <summary>
///     A group of a person's My Tasks: Recently assigned, which has no section, or one of their own sections with its name. It holds the tasks that are their
///     move, those that wait on others and those completed in the last 7 days, and names the folds at its foot they left open.
/// </summary>
public sealed record MyTaskGroup(
    long? SectionId,
    string? Name,
    IReadOnlyList<MyTaskRow> YourMove,
    IReadOnlyList<MyTaskRow> WaitingOnOthers,
    IReadOnlyList<MyTaskRow> CompletedThisWeek,
    IReadOnlyList<MyTaskFoldKind> OpenFolds)
{
    /// <summary>Whether the section is still being added.</summary>
    [JsonIgnore]
    public bool IsBeingAdded => SectionId < 0;

    /// <summary>Whether the person folded the whole group.</summary>
    public bool IsFolded { get; init; }

    /// <summary>The group <paramref name="section" /> is, or Recently assigned for null, holding what <paramref name="readout" /> read.</summary>
    public static MyTaskGroup From(MyTaskSection? section, MyTaskGroupReadout readout)
    {
        List<MyTaskFoldKind> open = Enum.GetValues<MyTaskFoldKind>().Where(kind => kind.IsOpenAtFirst() != readout.Turned.Contains(kind)).ToList();
        bool isFolded = !open.Remove(MyTaskFoldKind.WholeGroup);
        return new MyTaskGroup(section?.Id, section?.Name, readout.YourMove, readout.WaitingOnOthers, readout.CompletedThisWeek, open) { IsFolded = isFolded };
    }

    /// <summary>A section that is still being added under <paramref name="name" />, told from the others by <paramref name="id" />, which is below zero.</summary>
    public static MyTaskGroup BeingAdded(long id, string name) => new(id, name, [], [], [], []);

    /// <summary>Whether the person left the fold of <paramref name="kind" /> open.</summary>
    public bool IsLeftOpen(MyTaskFoldKind kind) => kind == MyTaskFoldKind.WholeGroup ? !IsFolded : OpenFolds.Contains(kind);

    /// <summary>The group under another <paramref name="name" />.</summary>
    public MyTaskGroup Renamed(string name) => this with { Name = name };

    /// <summary>The group with <paramref name="yourMove" /> and <paramref name="waitingOnOthers" /> in place of those it holds.</summary>
    public MyTaskGroup Holding(IReadOnlyList<MyTaskRow> yourMove, IReadOnlyList<MyTaskRow> waitingOnOthers) => this with { YourMove = yourMove, WaitingOnOthers = waitingOnOthers };

    /// <summary>The group with <paramref name="change" /> made to each of its rows.</summary>
    public MyTaskGroup Changing(Func<MyTaskRow, MyTaskRow> change) =>
        this with { YourMove = YourMove.Select(change).ToList(), WaitingOnOthers = WaitingOnOthers.Select(change).ToList(), CompletedThisWeek = CompletedThisWeek.Select(change).ToList() };

    /// <summary>The group with the tasks of <paramref name="other" /> after its own.</summary>
    public MyTaskGroup Taking(MyTaskGroup other) => this with
    {
        YourMove = [.. YourMove, .. other.YourMove],
        WaitingOnOthers = [.. WaitingOnOthers, .. other.WaitingOnOthers],
        CompletedThisWeek = [.. CompletedThisWeek, .. other.CompletedThisWeek],
    };

    /// <summary>The group without the task with <paramref name="taskId" />.</summary>
    public MyTaskGroup Without(long taskId) => this with
    {
        YourMove = YourMove.Where(row => row.Task.Id != taskId).ToList(),
        WaitingOnOthers = WaitingOnOthers.Where(row => row.Task.Id != taskId).ToList(),
        CompletedThisWeek = CompletedThisWeek.Where(row => row.Task.Id != taskId).ToList(),
    };

    /// <summary>The group with each of its parts in order of Due date, tasks without one last and those of one day as they stood.</summary>
    public MyTaskGroup ByDueDate() => this with { YourMove = Sorted(YourMove), WaitingOnOthers = Sorted(WaitingOnOthers), CompletedThisWeek = Sorted(CompletedThisWeek) };

    private static List<MyTaskRow> Sorted(IEnumerable<MyTaskRow> rows) => rows.OrderBy(row => row.Task.DueDate ?? DateOnly.MaxValue).ToList();
}
