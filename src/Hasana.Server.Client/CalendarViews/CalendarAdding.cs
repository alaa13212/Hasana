using Hasana.Server.Client.Components;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.CalendarViews;

/// <summary>A task being added on <paramref name="Day" /> of a Calendar view.</summary>
/// <param name="IsAtWeekEnd">Whether the day is among the last of its week, whose card opens towards the first.</param>
/// <param name="OnAdded">Runs once tasks were added otherwise; <paramref name="OnLeave" /> when the reader gives up adding it.</param>
public sealed record CalendarAdding(DateOnly Day, bool IsAtWeekEnd, EventCallback OnAdded, EventCallback OnLeave)
{
    /// <summary>Closes the card, shows a task at once and adds it, answering whether it was accepted; a refused one opens the card again.</summary>
    public required Func<AddedTask, Task<bool>> AddAtOnce { get; init; }

    /// <summary>The task the card opened again with; null for a new one.</summary>
    public AddedTask? Refused { get; init; }

    /// <summary>Runs with another day the reader picks for the task; without it the task keeps the day it was begun on.</summary>
    public EventCallback<DateOnly?> OnDay { get; init; }
}
