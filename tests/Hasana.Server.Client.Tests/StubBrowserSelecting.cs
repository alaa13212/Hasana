using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Selecting;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserSelecting" /> whose rows the test clicks, and which records those shown as selected.</summary>
internal sealed class StubBrowserSelecting : IBrowserSelecting
{
    private ISelectableRows? _rows;

    /// <summary>The element ids of the rows whose clicks are listened to.</summary>
    public IReadOnlyList<string> RowIds { get; private set; } = [];

    /// <summary>The element ids of the rows shown as selected.</summary>
    public IReadOnlyList<string> SelectedIds { get; private set; } = [];

    public Task<IRowMarks> ListenAsync(ISelectableRows rows)
    {
        _rows = rows;
        return Task.FromResult<IRowMarks>(new Marks(this));
    }

    /// <summary>Clicks each row with Ctrl.</summary>
    public async Task ToggleAsync(params string[] elementIds)
    {
        foreach (string elementId in elementIds)
            await _rows!.ToggleAsync(elementId);
    }

    /// <summary>Clicks a row with Shift.</summary>
    public Task ExtendToAsync(string elementId) => _rows!.ExtendToAsync(elementId);

    /// <summary>Clicks a row without a key.</summary>
    public Task ClickAsync() => _rows!.EndAsync();

    /// <summary>Clicks a row with the right button.</summary>
    public Task AskMenuAsync(RowMenuPlace place) => _rows!.ShowMenuAsync(place);

    private sealed class Marks(StubBrowserSelecting mouse) : IRowMarks
    {
        public Task MarkAsync(IReadOnlyList<string> rowIds, IReadOnlyList<string> selectedIds)
        {
            mouse.RowIds = rowIds;
            mouse.SelectedIds = selectedIds;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
