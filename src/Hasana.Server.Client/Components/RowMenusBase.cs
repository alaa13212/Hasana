using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Selecting;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>Lists whose rows each have a menu, which a right click on a row asks for.</summary>
public abstract class RowMenusBase : ComponentBase, IRowMenus, IAsyncDisposable
{
    private IAsyncDisposable? _listener;
    private bool _isDisposed;

    [Inject]
    private IBrowserSelecting Mouse { get; set; } = null!;

    [Inject]
    protected IBrowserShortcuts Browser { get; set; } = null!;

    /// <summary>The element ids of what surrounds the rows.</summary>
    protected abstract IReadOnlyList<string> SurroundingIds { get; }

    /// <summary>The element id of the row whose menu was asked for last; null for none.</summary>
    protected abstract string? AskedElementId { get; }

    public async ValueTask DisposeAsync()
    {
        _isDisposed = true;
        if (_listener is not null)
            await _listener.DisposeAsync();

        GC.SuppressFinalize(this);
    }

    public abstract Task ShowMenuAsync(RowMenuPlace place);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
            return;

        _listener = await Mouse.ListenForMenusAsync(this, SurroundingIds);
        if (_isDisposed)
            await _listener.DisposeAsync();
    }

    /// <summary>Puts focus on the row whose menu was closed.</summary>
    protected async Task ReturnFocusAsync()
    {
        await Browser.HighlightAsync(AskedElementId, true);
        await Browser.HighlightAsync(null, false);
    }
}
