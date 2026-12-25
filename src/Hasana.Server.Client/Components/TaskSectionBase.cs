using Hasana.Application.Tasks;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>A section of a task's page that takes formatted text and reads its data again for each new state of the task.</summary>
public abstract class TaskSectionBase : ActingComponentBase
{
    /// <summary>The task whose section shows.</summary>
    [Parameter, EditorRequired]
    public TaskDetail Detail { get; set; } = null!;

    /// <summary>The id of the project whose tasks come before others to mention; null for none.</summary>
    [Parameter]
    public long? ProjectId { get; set; }

    /// <summary>Classes added to the section; null for none.</summary>
    [Parameter]
    public string? Class { get; set; }

    protected override ReadSource LoadsFor => new(Detail);
}
