using Hasana.Server.Client.Browser;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserDragging" /> that records when dragging is switched on and off and lets the test drop a card where dragging was last switched on.</summary>
internal sealed class StubBrowserDragging : IBrowserDragging
{
    private Func<ItemDrop, Task>? _onDropped;
    private Func<ItemDrop, Task>? _onFirstDropped;
    private Func<SlotDrop, Task>? _onSlotDropped;
    private Func<DrawnLine, Task>? _onDrawn;

    /// <summary>How many times dragging was switched on.</summary>
    public int Enabled { get; private set; }

    /// <summary>How many times dragging onto slots was switched on.</summary>
    public int SlotsEnabled { get; private set; }

    /// <summary>Whether lines can be drawn now.</summary>
    public bool IsDrawing => _onDrawn is not null;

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

    public Task<IAsyncDisposable> EnableDrawingAsync(ElementReference root, Func<DrawnLine, Task> onDrawn)
    {
        _onDrawn = onDrawn;
        return Task.FromResult<IAsyncDisposable>(new StopWatching(() => _onDrawn = _onDrawn == onDrawn ? null : _onDrawn));
    }

    /// <summary>Draws a line between two bars as the browser would.</summary>
    public Task DrawAsync(DrawnLine line) => _onDrawn!(line);

    /// <summary>Drops an item on a slot as the browser would.</summary>
    public Task DropOnSlotAsync(SlotDrop drop) => _onSlotDropped!(drop);

    /// <summary>Drops a card as the browser would.</summary>
    public Task DropAsync(ItemDrop drop) => _onDropped!(drop);

    /// <summary>Drops a row in the list dragging was first switched on for.</summary>
    public Task DropOnFirstAsync(ItemDrop drop) => _onFirstDropped!(drop);
}
