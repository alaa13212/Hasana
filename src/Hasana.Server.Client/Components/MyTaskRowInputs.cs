// ReSharper disable NotAccessedPositionalProperty.Global, UnusedAutoPropertyAccessor.Global -- only the comparison reads the day, the address, the groups and the rights here; the row takes them from the calendar, the page and TaskRowEditing.
using Hasana.Application.MyWork;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Selecting;

namespace Hasana.Server.Client.Components;

/// <summary>What a task's row in the list or card on the board of My Tasks shows and offers: the task, whether it waits on others, whether it is open, and the day its dates are written on, null while that is not known.</summary>
public sealed record MyTaskRowInputs(MyTaskRow Row, bool IsWaiting, bool IsOpen, DateOnly? Today)
{
    /// <summary>The address of the page with no task open, which that of the task extends.</summary>
    public required string PageAddress { get; init; }

    /// <summary>The groups of the page, among which the menu of the task offers the others than its own; the same list as long as they are the same.</summary>
    public required IReadOnlyList<PlaceSection> Groups { get; init; }

    /// <summary>Whether the person drags the task to its place.</summary>
    public bool CanDrag { get; init; }

    /// <summary>Whether a task above it changes places with it.</summary>
    public bool CanMoveUp { get; init; }

    /// <summary>Whether a task below it changes places with it.</summary>
    public bool CanMoveDown { get; init; }

    /// <summary>What the reader may change of the task from its row; null while that is not known, and on a card.</summary>
    public TaskRowRights? Rights { get; init; }
}
