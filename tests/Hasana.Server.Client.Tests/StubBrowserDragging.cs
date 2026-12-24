using Hasana.Server.Client.Browser;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserDragging" /> that records when dragging is switched on and off and lets the test drop a card where dragging was last switched on.</summary>
internal sealed class StubBrowserDragging : IBrowserDragging
{
    private Func<ItemDrop, Task>? _onDropped;
    private Func<ItemDrop, Task>? _onFirstDropped;
    private Func<SlotDrop, Task>? _onSlotDropped;
    private Func<WidgetDrop, Task>? _onWidgetDropped;
    private TimelineGestures? _gestures;
    private CalendarGestures? _calendar;

    /// <summary>How many times dragging was switched on.</summary>
    public int Enabled { get; private set; }

    /// <summary>How many times dragging onto slots was switched on.</summary>
    public int SlotsEnabled { get; private set; }

    /// <summary>How many times dragging and drawing on a Timeline were switched on.</summary>
    public int TimelinesEnabled { get; private set; }

    /// <summary>Whether bars can be dragged and lines drawn on a Timeline now.</summary>
    public bool IsTimelineOn => _gestures is not null;

    /// <summary>Whether dragging is on now.</summary>
    public bool IsDragging => _onDropped is not null;

    public Task<IAsyncDisposable> EnableAsync(ElementReference board, Func<ItemDrop, Task> onDropped)
    {
        Enabled++;
        _onDropped = onDropped;
        _onFirstDropped ??= onDropped;
        return Task.FromResult<IAsyncDisposable>(new StopWatching(() => _onDropped = _onDropped == onDropped ? null : _onDropped));
    }

    public Task<IAsyncDisposable> EnableSlotsAsync(ElementReference root, Func<SlotDrop, Task> onDropped)
    {
        SlotsEnabled++;
        _onSlotDropped = onDropped;
        return Task.FromResult<IAsyncDisposable>(new StopWatching(() => _onSlotDropped = _onSlotDropped == onDropped ? null : _onSlotDropped));
    }

    public Task<IAsyncDisposable> EnableWidgetsAsync(ElementReference root, Func<WidgetDrop, Task> onDropped)
    {
        _onWidgetDropped = onDropped;
        return Task.FromResult<IAsyncDisposable>(new StopWatching(() => _onWidgetDropped = null));
    }

    public Task<IAsyncDisposable> EnableTimelineAsync(ElementReference timeline, TimelineGestures gestures)
    {
        TimelinesEnabled++;
        _gestures = gestures;
        return Task.FromResult<IAsyncDisposable>(new StopWatching(() => _gestures = _gestures == gestures ? null : _gestures));
    }

    public Task<IAsyncDisposable> EnableCalendarAsync(ElementReference calendar, CalendarGestures gestures)
    {
        _calendar = gestures;
        return Task.FromResult<IAsyncDisposable>(new StopWatching(() => _calendar = null));
    }

    /// <summary>Drags a task on a Calendar view as the browser would.</summary>
    public Task DragOnCalendarAsync(CalendarDrag drag) => _calendar!.OnDragged(drag);

    /// <summary>Turns the page of a Calendar view as the browser would while a task is held at its edge.</summary>
    public Task TurnCalendarAsync(int count) => _calendar!.OnTurned(count);

    /// <summary>Drags a bar on the Timeline as the browser would.</summary>
    public Task DragOnTimelineAsync(TimelineDrag drag) => _gestures!.OnDragged(drag);

    /// <summary>Drags one of the project's dates on the Timeline as the browser would.</summary>
    public Task DragDateAsync(TimelineFlagDrag drag) => _gestures!.OnFlagDragged(drag);

    /// <summary>Drags an undated task onto the Timeline as the browser would.</summary>
    public Task ScheduleAsync(TimelineScheduling drag) => _gestures!.OnScheduled(drag);

    /// <summary>Draws a line between two bars as the browser would.</summary>
    public Task DrawAsync(DrawnLine line) => _gestures!.OnDrawn(line);

    /// <summary>Drops an item on a slot as the browser would.</summary>
    public Task DropOnSlotAsync(SlotDrop drop) => _onSlotDropped!(drop);

    /// <summary>Drops a Widget as the browser would.</summary>
    public Task DropWidgetAsync(WidgetDrop drop) => _onWidgetDropped!(drop);

    /// <summary>Drops a card as the browser would.</summary>
    public Task DropAsync(ItemDrop drop) => _onDropped!(drop);

    /// <summary>Drops a row in the list dragging was first switched on for.</summary>
    public Task DropOnFirstAsync(ItemDrop drop) => _onFirstDropped!(drop);
}
