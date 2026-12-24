using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>What the browser lets people drag, by mouse or touch: items in lists, columns or slots, Widgets, bars, dates and undated tasks on a Timeline, tasks on a Calendar view, and lines from one bar to another.</summary>
public interface IBrowserDragging
{
    /// <summary>
    ///     Lets the items in the drop lists under <paramref name="root" /> be dragged between them, by their handles when they have
    ///     any, until the returned handle is disposed, passing each drop to <paramref name="onDropped" /> and leaving the items where the page drew them.
    /// </summary>
    Task<IAsyncDisposable> EnableAsync(ElementReference root, Func<ItemDrop, Task> onDropped);

    /// <summary>
    ///     Lets the items of the slot lists under <paramref name="root" />, as lists come and go there, be dragged onto its slots until the returned handle
    ///     is disposed, passing each drop to <paramref name="onDropped" /> and leaving the items where the page drew them.
    /// </summary>
    Task<IAsyncDisposable> EnableSlotsAsync(ElementReference root, Func<SlotDrop, Task> onDropped);

    /// <summary>
    ///     Lets the Widgets in the grid <paramref name="root" /> be dragged by their handles, with a line where one will land, until the returned handle is
    ///     disposed, passing each drop to <paramref name="onDropped" /> and leaving the Widgets where the page drew them.
    /// </summary>
    Task<IAsyncDisposable> EnableWidgetsAsync(ElementReference root, Func<WidgetDrop, Task> onDropped);

    /// <summary>
    ///     Until the returned handle is disposed, lets the bars and the project's dates on the chart in <paramref name="timeline" /> be dragged by whole days and the
    ///     undated tasks beside it be dragged onto a day, leaving them where the page draws them, and lines be drawn from the dot of one bar onto another, passing each
    ///     to <paramref name="gestures" />, and lets Enter and Space click the line that has focus.
    /// </summary>
    Task<IAsyncDisposable> EnableTimelineAsync(ElementReference timeline, TimelineGestures gestures);

    /// <summary>
    ///     Until the returned handle is disposed, lets the tasks of the calendar in <paramref name="calendar" /> and the undated ones beside it be dragged onto a day, leaving
    ///     them where the page draws them, and tells <paramref name="gestures" /> of each step and of each page to turn.
    /// </summary>
    Task<IAsyncDisposable> EnableCalendarAsync(ElementReference calendar, CalendarGestures gestures);
}
