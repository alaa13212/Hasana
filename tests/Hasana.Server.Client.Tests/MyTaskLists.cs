using Hasana.Application.MyWork;

namespace Hasana.Server.Client.Tests;

/// <summary>My Tasks as the server answers them.</summary>
internal static class MyTaskLists
{
    /// <summary>My Tasks of a person with no sections, whose move <paramref name="yourMove" /> is.</summary>
    public static MyTasks Of(params MyTaskRow[] yourMove) => new([Group(yourMove)]);

    /// <summary>Recently assigned holding <paramref name="yourMove" />, with nothing waiting or completed and both folds closed.</summary>
    public static MyTaskGroup Group(params MyTaskRow[] yourMove) => new(null, null, yourMove, [], [], []);
}
