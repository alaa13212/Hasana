using Hasana.Server.Client.Browser;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>Keeps dragging on for the drop lists under one element, as lists come and go.</summary>
internal sealed class ListDragging(IBrowserDragging dragging, Func<ItemDrop, Task> onDropped) : IAsyncDisposable
{
    private IAsyncDisposable? _enabled;
    private string _lists = string.Empty;

    /// <summary>Switches dragging on again under <paramref name="root" /> when <paramref name="lists" />, which names the drop lists there now, differs from before; off for none.</summary>
    public async Task FollowAsync(ElementReference root, string lists)
    {
        if (lists == _lists)
            return;

        _lists = lists;
        await DisposeAsync();
        _enabled = lists.Length == 0 ? null : await dragging.EnableAsync(root, onDropped);
    }

    public async ValueTask DisposeAsync()
    {
        if (_enabled is not { } enabled)
            return;

        _enabled = null;
        await enabled.DisposeAsync();
    }
}
