using Bunit;
using Hasana.Server.Client.Components;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>Finds the marks after a task's name, which render with its row alone.</summary>
internal static class RowMarks
{
    /// <summary>The marks of the task with <paramref name="taskId" /> on <paramref name="page" />.</summary>
    public static IRenderedComponent<TaskFlags> Of(IRenderedComponent<IComponent> page, long taskId) =>
        page.FindComponents<TaskFlags>().First(flags => flags.Instance.Task.Id == taskId);
}
