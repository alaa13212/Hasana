using Hasana.Domain.Tasks;
using Hasana.Server.Client.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserCelebrations" /> over <c>js/celebrations.js</c>.</summary>
internal sealed class BrowserCelebrations(IJSRuntime js, TimeProvider clock) : IBrowserCelebrations
{
    private const string IMPORT = "import";
    private const string MODULE = "./js/celebrations.js";
    private const string PLAY = "play";
    private const string WHEN_SHOWN = "whenShown";

    /// <summary>How long the module may take to load; a celebration that comes later is not worth playing.</summary>
    private static readonly TimeSpan LOAD_LIMIT = TimeSpan.FromSeconds(3);

    public Task PlayAsync(ElementReference canvas, IReadOnlyList<Celebration> celebrations) => TryCallAsync(PLAY, canvas, celebrations.Select(CelebrationArt.NameOf).ToArray());

    public Task WhenShownAsync() => TryCallAsync(WHEN_SHOWN);

    /// <summary>Runs <paramref name="function" /> of the module to its end; one the browser fails, or whose module does not load in time, ends at once.</summary>
    private async Task TryCallAsync(string function, params object[] arguments)
    {
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE).AsTask().WaitAsync(LOAD_LIMIT, clock);
            await module.InvokeVoidAsync(function, arguments);
        }
        catch (Exception exception) when (exception is JSException or TimeoutException)
        {
        }
    }
}
