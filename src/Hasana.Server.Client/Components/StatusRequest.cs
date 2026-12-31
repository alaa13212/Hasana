using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>A person's request to move a task to a status, with how many open tasks it waits on by finish to start.</summary>
public sealed record StatusRequest(long TaskId, string Name, WorkStatus Status, int OpenBlockingCount)
{
    /// <summary>The status the task has; null when that is not known.</summary>
    public WorkStatus? Before { get; init; }

    /// <summary>How many Expected deliverables of the task are missing.</summary>
    public int MissingCount { get; init; }

    /// <summary>What those go by; null while that is not known.</summary>
    public IReadOnlyList<ExpectedDeliverableName>? MissingNames { get; init; }

    /// <summary>Whether the task repeats, which has completing it make its next copy.</summary>
    public bool IsRepeating { get; init; }

    /// <summary>Says, while the change shows already, whether it is still to be sent; null to send it at once.</summary>
    public Func<Task<bool>>? ConfirmAsync { get; init; }

    /// <summary>Whether the server is known to offer Undo once it takes the request.</summary>
    public bool IsUndoable => Status switch
    {
        WorkStatus.ToDo => Before is WorkStatus.Done or WorkStatus.InProgress,
        WorkStatus.InProgress => Before == WorkStatus.ToDo,
        WorkStatus.Done => Before?.IsClosed() == false && !IsRepeating,
        _ => false,
    };

    /// <summary>Whether the request starts or completes a task that still waits on open tasks.</summary>
    public bool IsWhileWaiting => OpenBlockingCount > 0 && Status.StartsOrCompletes();

    /// <summary>Whether the request completes a task while Expected deliverables are missing.</summary>
    public bool IsWhileMissing => MissingCount > 0 && Status == WorkStatus.Done;

    /// <summary>Whether the person is asked to confirm the request.</summary>
    public bool ShouldWarn => IsWhileWaiting || IsWhileMissing;

    /// <summary>The request to move <paramref name="task" /> to <paramref name="status" />.</summary>
    public static StatusRequest From(TaskRow task, WorkStatus status) => new(task.Id, task.Name, status, task.OpenBlockingCount) { Before = task.Status, MissingCount = task.Expected.Missing };

    /// <summary>The request to move <paramref name="task" /> to <paramref name="status" />.</summary>
    public static StatusRequest From(TaskDetail task, WorkStatus status) => new(task.Id, task.Name, status, task.Dependencies.OpenBlockingCount)
    {
        Before = task.Status,
        IsRepeating = task.Repeat is not null,
        MissingCount = task.MissingExpectedCount,
        MissingNames = task.Expected.HasItems ? task.Expected.MissingNames : null,
    };

    /// <summary>The request once the missing Expected deliverables turn out to go by <paramref name="names" />.</summary>
    public StatusRequest WithMissing(IReadOnlyList<ExpectedDeliverableName> names) => this with { MissingCount = names.Count, MissingNames = names };
}
