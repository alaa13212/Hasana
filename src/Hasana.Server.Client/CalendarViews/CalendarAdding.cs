using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.CalendarViews;

/// <summary>A task being added on <paramref name="Day" /> of a Calendar view.</summary>
/// <param name="IsAtWeekEnd">Whether the day is among the last of its week, whose card opens towards the first.</param>
/// <param name="OnAdded">Runs once the task was added; <paramref name="OnLeave" /> when the reader gives up adding it.</param>
public sealed record CalendarAdding(DateOnly Day, bool IsAtWeekEnd, EventCallback OnAdded, EventCallback OnLeave);
