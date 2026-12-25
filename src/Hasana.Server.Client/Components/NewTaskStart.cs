using Hasana.Application.Tasks;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>What the pane of a new task starts with when the task is made of something else, such as a Private note.</summary>
public sealed record NewTaskStart
{
    /// <summary>The name the task has at first.</summary>
    public required string Name { get; init; }

    /// <summary>What the task takes along, shown under its fields.</summary>
    public required RenderFragment Details { get; init; }

    /// <summary>Makes the task of the answers, in place of an empty one, and answers its id.</summary>
    public required Func<NewTaskForm, Task<long>> Create { get; init; }

    /// <summary>The element id of the button that opened the pane.</summary>
    public required string ButtonId { get; init; }
}
