using Hasana.Server.Client.Selecting;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary>What <c>js/selecting.js</c> calls when the menu of a task is asked for.</summary>
public sealed class MenuReceiver(IRowMenus menus)
{
    [JSInvokable]
    public Task MenuAskedAsync(RowMenuPlace place) => menus.ShowMenuAsync(place);
}
