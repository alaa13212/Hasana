using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary>The script module at <paramref name="address" />, whose failures in the browser are let pass.</summary>
internal sealed class ScriptModule(IJSRuntime js, string address)
{
    private const string IMPORT = "import";

    /// <summary>What <paramref name="function" /> of the module answers; the default when the browser fails it.</summary>
    public async Task<T?> TryCallAsync<T>(string function, params object?[] arguments)
    {
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, address);
            return await module.InvokeAsync<T?>(function, arguments);
        }
        catch (JSException)
        {
            return default;
        }
    }
}
