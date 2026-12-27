using Hasana.Application.MyWork;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Selecting;

namespace Hasana.Server.Client.Extensions;

/// <summary>A person's My Tasks as they stand once a change of theirs is made, before the server says so.</summary>
public static class MyTasksChanges
{
    /// <summary>My Tasks with <paramref name="change" /> made to its task.</summary>
    public static MyTasks WithRow(this MyTasks mine, RowChange change) => change switch
    {
        { IsRemoval: true } => mine.WithGroups(group => group.Without(change.TaskId)),
        { Copy: { } copy } => mine.WithGroups(group => group.Copying(change.TaskId, copy)),
        _ => mine.WithGroups(group => group.Changing(row => row.Task.Id == change.TaskId ? row.With(change.Make(row.Task)).Settling(change.Settled) : row)),
    };

    /// <summary>My Tasks with <paramref name="change" /> made to its tasks, those it moves going on top of a group they are not in yet.</summary>
    public static MyTasks WithSelection(this MyTasks mine, SelectionChange change)
    {
        if (change.Move is not { } move)
            return change.MadeTo(mine, WithRow);

        IEnumerable<long> there = mine.Groups.Where(group => group.SectionId == move.SectionId).SelectMany(group => group.YourMove.Concat(group.WaitingOnOthers)).Select(row => row.Task.Id);
        return mine.WithTasksMoved(move.TaskIds.Except(there).ToList(), new MoveMyTaskForm { SectionId = move.SectionId, IsOnTop = true });
    }

    /// <summary>My Tasks with the tasks <paramref name="taskIds" /> in the group and before the task <paramref name="form" /> names, each among those it is ordered with.</summary>
    public static MyTasks WithTasksMoved(this MyTasks mine, IReadOnlyList<long> taskIds, MoveMyTaskForm form)
    {
        if (mine.Groups.All(group => group.SectionId != form.SectionId))
            return mine;

        List<MyTaskRow> yours = mine.YourMove.Where(IsMoving).ToList();
        List<MyTaskRow> waiting = mine.WaitingOnOthers.Where(IsMoving).ToList();
        return mine.WithGroups(group =>
        {
            bool isInto = group.SectionId == form.SectionId;
            return group.Holding(Placed(group.YourMove, isInto ? yours : []), Placed(group.WaitingOnOthers, isInto ? waiting : []));
        });

        bool IsMoving(MyTaskRow row) => taskIds.Contains(row.Task.Id);

        List<MyTaskRow> Placed(IReadOnlyList<MyTaskRow> rows, List<MyTaskRow> moving)
        {
            List<MyTaskRow> placed = rows.Where(row => !IsMoving(row)).ToList();
            int before = placed.FindIndex(row => row.Task.Id == form.BeforeTaskId);
            placed.InsertRange(form.IsOnTop ? 0 : before < 0 ? placed.Count : before, moving);
            return placed;
        }
    }

    /// <summary>My Tasks with the person's own section <paramref name="form" /> names in its new place, after Recently assigned.</summary>
    public static MyTasks WithSectionMoved(this MyTasks mine, MoveMyTaskSectionForm form)
    {
        List<MyTaskGroup> groups = mine.Groups.ToList();
        int from = groups.FindIndex(group => group.SectionId == form.SectionId);
        if (from < 0)
            return mine;

        MyTaskGroup moved = groups[from];
        groups.RemoveAt(from);
        groups.Insert(Math.Clamp(from + form.Places, Math.Min(1, groups.Count), groups.Count), moved);
        return new MyTasks(groups);
    }

    /// <summary>My Tasks with the person's own section <paramref name="form" /> names under its new name.</summary>
    public static MyTasks WithSectionRenamed(this MyTasks mine, RenameMyTaskSectionForm form) =>
        mine.WithGroups(group => group.SectionId == form.SectionId ? group.Renamed(form.Name.Trim()) : group);

    /// <summary>My Tasks with <paramref name="added" /> after the last section.</summary>
    public static MyTasks WithSectionAdded(this MyTasks mine, MyTaskGroup added) => new([.. mine.Groups, added]);

    /// <summary>My Tasks without the person's own section with <paramref name="sectionId" />, whose tasks go after those in Recently assigned.</summary>
    public static MyTasks WithSectionRemoved(this MyTasks mine, long sectionId)
    {
        if (mine.Groups.FirstOrDefault(group => group.SectionId == sectionId) is not { } removed)
            return mine;

        return new MyTasks(mine.Groups.Where(group => group != removed).Select(group => group.SectionId is null ? group.Taking(removed) : group).ToList());
    }

    private static MyTasks WithGroups(this MyTasks mine, Func<MyTaskGroup, MyTaskGroup> change) => new(mine.Groups.Select(change).ToList());
}
