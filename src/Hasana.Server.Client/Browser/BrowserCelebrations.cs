using Hasana.Domain.Tasks;
using Hasana.Server.Client.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserCelebrations" /> over <c>js/celebrations.js</c>.</summary>
internal sealed class BrowserCelebrations(IJSRuntime js) : IBrowserCelebrations
{
    private const string IMPORT = "import";
    private const string MODULE = "./js/celebrations.js";
    private const string PLAY = "play";

    public async Task PlayAsync(ElementReference canvas, Celebration celebration)
    {
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            await module.InvokeVoidAsync(PLAY, canvas, CelebrationArt.NameOf(celebration));
        }
        catch (JSException)
        {
        }
    }
}
