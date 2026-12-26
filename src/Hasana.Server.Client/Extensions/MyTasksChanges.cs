using Hasana.Application.MyWork;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Extensions;

/// <summary>A person's My Tasks as they stand once a change of theirs is made, before the server says so.</summary>
public static class MyTasksChanges
{
    /// <summary>My Tasks with <paramref name="change" /> made to its task.</summary>
    public static MyTasks WithRow(this MyTasks mine, RowChange change) => mine.WithGroups(group => group.Changing(row => row.Task.Id == change.TaskId ? row.With(change.Make(row.Task)) : row));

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

    private static MyTasks WithGroups(this MyTasks mine, Func<MyTaskGroup, MyTaskGroup> change) => new(mine.Groups.Select(change).ToList());
}
