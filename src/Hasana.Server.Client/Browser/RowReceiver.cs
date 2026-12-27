using Hasana.Server.Client.Selecting;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary>What <c>js/selecting.js</c> calls when a row is clicked.</summary>
public sealed class RowReceiver(ISelectableRows rows)
{
    [JSInvokable]
    public Task ToggledAsync(string elementId) => rows.ToggleAsync(elementId);

    [JSInvokable]
    public Task ExtendedAsync(string elementId) => rows.ExtendToAsync(elementId);

    [JSInvokable]
    public Task ClickedAsync() => rows.EndAsync();

    [JSInvokable]
    public Task MenuAskedAsync(RowMenuPlace place) => rows.ShowMenuAsync(place);
}
