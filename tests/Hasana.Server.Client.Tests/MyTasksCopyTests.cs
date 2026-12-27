using Hasana.Application.MyWork;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Tests;

/// <summary>My Tasks as they show a copy of a task before the server made it.</summary>
public sealed class MyTasksCopyTests
{
    private const long COPIED = 11;

    private static readonly TaskRow COPY = new(-1, "Rig the cape (copy)", WorkStatus.ToDo, 0);

    [Fact]
    public void A_copy_goes_right_after_its_task_and_waits_on_nobody()
    {
        MyTasks mine = new([MyTaskLists.Group(RowOf(COPIED, true) with { IsBack = true, WaitsOn = [new WaitedOn("Rig")] }, RowOf(12, true))]);

        MyTaskGroup group = Assert.Single(mine.WithRow(RowChange.CopyOf(COPIED, COPY)).Groups);

        Assert.Equal([COPIED, COPY.Id, 12], group.YourMove.Select(row => row.Task.Id));
        Assert.False(group.YourMove[1].IsBack);
        Assert.Empty(group.YourMove[1].WaitsOn);
    }

    [Fact]
    public void A_copy_of_a_completed_task_is_the_persons_move()
    {
        MyTasks mine = new([MyTaskLists.Group(RowOf(12, true)) with { CompletedThisWeek = [RowOf(COPIED, true)] }]);

        MyTaskGroup group = Assert.Single(mine.WithRow(RowChange.CopyOf(COPIED, COPY)).Groups);

        Assert.Equal([12, COPY.Id], group.YourMove.Select(row => row.Task.Id));
        Assert.Single(group.CompletedThisWeek);
    }

    [Fact]
    public void A_task_of_somebody_else_gives_no_copy()
    {
        MyTasks mine = new([MyTaskLists.Group(RowOf(COPIED, false))]);

        Assert.Single(Assert.Single(mine.WithRow(RowChange.CopyOf(COPIED, COPY)).Groups).YourMove);
    }

    private static MyTaskRow RowOf(long id, bool isAssigned) => new(new TaskRow(id, "Rig the cape", WorkStatus.ToDo, 0), null, isAssigned);
}
