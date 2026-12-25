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

    /// <summary>How long the module may take to load; a celebration that comes later is not worth playing.</summary>
    private static readonly TimeSpan LOAD_LIMIT = TimeSpan.FromSeconds(3);

    public async Task PlayAsync(ElementReference canvas, Celebration celebration)
    {
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE).AsTask().WaitAsync(LOAD_LIMIT, clock);
            await module.InvokeVoidAsync(PLAY, canvas, CelebrationArt.NameOf(celebration));
        }
        catch (Exception exception) when (exception is JSException or TimeoutException)
        {
        }
    }
}
