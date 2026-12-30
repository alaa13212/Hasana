using System.Text.Json.Serialization;
using Hasana.Domain.Calendar;
using Hasana.Domain.Projects;

namespace Hasana.Application.MyWork;

/// <summary>A person's My Tasks in the order they keep them: Recently assigned first, then their own sections.</summary>
public sealed record MyTasks(IReadOnlyList<MyTaskGroup> Groups)
{
    /// <summary>The tasks of every group that are the person's move, in order.</summary>
    [JsonIgnore]
    public IReadOnlyList<MyTaskRow> YourMove => Groups.SelectMany(group => group.YourMove).ToList();

    /// <summary>The tasks of every group that wait on others, in order.</summary>
    [JsonIgnore]
    public IReadOnlyList<MyTaskRow> WaitingOnOthers => Groups.SelectMany(group => group.WaitingOnOthers).ToList();

    /// <summary>The tasks of every group completed in the last 7 days, in order.</summary>
    [JsonIgnore]
    public IReadOnlyList<MyTaskRow> CompletedThisWeek => Groups.SelectMany(group => group.CompletedThisWeek).ToList();

    /// <summary>
    ///     My Tasks as they fall into groups by when they are due, read today by <paramref name="calendar" />; as they stand once the person
    ///     has a section of their own, and while none of the tasks that are their move has a Due date.
    /// </summary>
    public MyTasks BySpan(WorkingCalendar calendar) =>
        Groups is [{ SectionId: null } assigned] && assigned.YourMove.Any(row => row.Task.DueDate is not null) ? new MyTasks(assigned.BySpan(calendar)) : this;

    /// <summary>My Tasks with the tasks of each group by <paramref name="sort" />.</summary>
    public MyTasks By(TaskSort sort) => new(Groups.Select(group => group.By(sort)).ToList());
}
