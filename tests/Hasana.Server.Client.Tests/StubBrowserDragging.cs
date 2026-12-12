using Hasana.Server.Client.Browser;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserDragging" /> that records when dragging is switched on and off and lets the test drop a card where dragging was last switched on.</summary>
internal sealed class StubBrowserDragging : IBrowserDragging
{
    private Func<TaskDrop, Task>? _onDropped;

    /// <summary>How many times dragging was switched on.</summary>
    public int Enabled { get; private set; }

    /// <summary>Whether dragging is on now.</summary>
    public bool IsDragging => _onDropped is not null;

    public Task<IAsyncDisposable> EnableAsync(ElementReference board, Func<TaskDrop, Task> onDropped)
    {
        Enabled++;
        _onDropped = onDropped;
        return Task.FromResult<IAsyncDisposable>(new Stop(() => _onDropped = _onDropped == onDropped ? null : _onDropped));
    }

    /// <summary>Drops a card as the browser would.</summary>
    public Task DropAsync(TaskDrop drop) => _onDropped!(drop);

    private sealed class Stop(Action stop) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            stop();
            return ValueTask.CompletedTask;
        }
    }
}
