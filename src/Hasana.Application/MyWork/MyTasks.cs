using System.Text.Json.Serialization;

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

    /// <summary>My Tasks with the tasks of each group in order of Due date.</summary>
    public MyTasks ByDueDate() => new(Groups.Select(group => group.ByDueDate()).ToList());
}
