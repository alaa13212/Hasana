using Microsoft.JSInterop;

namespace Hasana.Server.Client.Extensions;

/// <summary>Removes listeners that the scripts in <c>js/</c> added.</summary>
internal static class ScriptListeners
{
    private const string REMOVE = "remove";

    /// <summary>Stops <paramref name="listener" /> and lets go of its handle; one whose page is gone is left alone.</summary>
    public static async ValueTask RemoveAsync(this IJSObjectReference listener)
    {
        try
        {
            await listener.InvokeVoidAsync(REMOVE);
            await listener.DisposeAsync();
        }
        catch (JSException)
        {
        }
        catch (JSDisconnectedException)
        {
        }
    }
}
