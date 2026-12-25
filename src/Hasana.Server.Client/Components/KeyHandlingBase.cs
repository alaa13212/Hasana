using Hasana.Server.Client.Browser;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>A component with an element that handles some keys in place of the browser.</summary>
public abstract class KeyHandlingBase : ComponentBase, IAsyncDisposable
{
    private IAsyncDisposable? _keyDefaults;

    /// <summary>The element that handles the keys.</summary>
    protected ElementReference KeyTarget { get; set; }

    /// <summary>The keys the element handles.</summary>
    protected abstract IReadOnlyList<string> HandledKeys { get; }

    [Inject]
    private IBrowserKeyboard Keyboard { get; set; } = null!;

    public async ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        if (_keyDefaults is not null)
            await _keyDefaults.DisposeAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
            _keyDefaults = await Keyboard.PreventDefaultsAsync(KeyTarget, HandledKeys);
    }
}
