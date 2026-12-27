using Hasana.Application.Tasks;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>A part of the Task pane that changes the task in place.</summary>
public abstract class TaskPartBase : ActingComponentBase
{
    /// <summary>The task as the pane shows it.</summary>
    [Parameter, EditorRequired]
    public TaskDetail Detail { get; set; } = null!;

    /// <summary>What shows the changes made here at once.</summary>
    [Parameter, EditorRequired]
    public ShownWithChanges<TaskDetail> Changes { get; set; } = null!;

    /// <summary>The task as it was last read, which a part that reads more reads it for.</summary>
    protected TaskDetail LastRead => Changes.Read ?? Detail;

    /// <summary>Shows <paramref name="make" /> at once and runs <paramref name="send" />, taking the change back with the reason when it is refused.</summary>
    protected void Change(Func<TaskDetail, TaskDetail> make, Func<Task> send) => RunAside(() => ChangeAsync(make, send));

    /// <summary>Does what <see cref="Change" /> does and waits until the change was sent and the task read again.</summary>
    protected Task ChangeAsync(Func<TaskDetail, TaskDetail> make, Func<Task> send) => ActAsync(() => Changes.MakeAsync(make, send), shouldReload: false);
}
