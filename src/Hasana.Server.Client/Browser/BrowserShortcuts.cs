using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Shortcuts;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserShortcuts" /> over <c>js/shortcuts.js</c>.</summary>
internal sealed class BrowserShortcuts(IJSRuntime js) : IBrowserShortcuts
{
    private const string IMPORT = "import";
    private const string MODULE = "./js/shortcuts.js";
    private const string LISTEN = "listen";
    private const string IS_MAC = "isMac";
    private const string HIGHLIGHT = "highlight";

    public async Task<IShortcutListener?> ListenAsync(IReadOnlyList<ShortcutKey> keys, Func<ShortcutPress, Task> onPressed)
    {
        DotNetObjectReference<ShortcutReceiver> receiver = DotNetObjectReference.Create(new ShortcutReceiver(onPressed));
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            bool isMac = await module.InvokeAsync<bool>(IS_MAC);
            return new ShortcutListener(await module.InvokeAsync<IJSObjectReference>(LISTEN, keys, receiver), receiver, isMac);
        }
        catch (JSException)
        {
            receiver.Dispose();
            return null;
        }
    }

    public async Task HighlightAsync(string? elementId, bool shouldReach)
    {
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            await module.InvokeVoidAsync(HIGHLIGHT, elementId, shouldReach);
        }
        catch (JSException)
        {
        }
    }

    private sealed class ShortcutListener(IJSObjectReference listener, IDisposable receiver, bool isMac) : IShortcutListener
    {
        private const string TURN_LETTERS = "turnLetters";

        public bool IsMac => isMac;

        public async Task TurnLettersAsync(bool isOn)
        {
            try
            {
                await listener.InvokeVoidAsync(TURN_LETTERS, isOn);
            }
            catch (JSException)
            {
            }
        }

        public async ValueTask DisposeAsync()
        {
            await listener.RemoveAsync();
            receiver.Dispose();
        }
    }
}
