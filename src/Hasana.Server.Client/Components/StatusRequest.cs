using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>A person's request to move a task to a status, with how many open tasks it waits on by finish to start.</summary>
public sealed record StatusRequest(long TaskId, string Name, WorkStatus Status, int OpenBlockingCount)
{
    /// <summary>Whether the request starts or completes a task that still waits on open tasks, which is what asks the person to confirm.</summary>
    public bool ShouldWarn => OpenBlockingCount > 0 && Status.StartsOrCompletes();

    /// <summary>The request to move <paramref name="task" /> to <paramref name="status" />.</summary>
    public static StatusRequest From(TaskRow task, WorkStatus status) => new(task.Id, task.Name, status, task.OpenBlockingCount);

    /// <summary>The request to move <paramref name="task" /> to <paramref name="status" />.</summary>
    public static StatusRequest From(TaskDetail task, WorkStatus status) => new(task.Id, task.Name, status, task.Dependencies.OpenBlockingCount);
}
