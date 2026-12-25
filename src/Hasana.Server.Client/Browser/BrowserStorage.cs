using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserStorage" /> over <c>window.localStorage</c>.</summary>
internal sealed class BrowserStorage(IJSRuntime js) : IBrowserStorage
{
    private const string MODULE = "./js/stored.js";
    private const string LIST = "list";
    private const string SWAP = "swap";
    private const string GET_ITEM = "localStorage.getItem";
    private const string SET_ITEM = "localStorage.setItem";
    private const string REMOVE_ITEM = "localStorage.removeItem";

    private readonly ScriptModule _module = new(js, MODULE);

    public async Task<string?> GetAsync(string key)
    {
        try
        {
            return await js.InvokeAsync<string?>(GET_ITEM, key);
        }
        catch (JSException)
        {
            return null;
        }
    }

    public async Task<bool> SetAsync(string key, string value)
    {
        try
        {
            await js.InvokeVoidAsync(SET_ITEM, key, value);
            return true;
        }
        catch (JSException)
        {
            return false;
        }
    }

    public async Task RemoveAsync(string key)
    {
        try
        {
            await js.InvokeVoidAsync(REMOVE_ITEM, key);
        }
        catch (JSException)
        {
        }
    }

    public async Task<IReadOnlyDictionary<string, string>> ListAsync(string prefix) => await _module.TryCallAsync<Dictionary<string, string>>(LIST, prefix) ?? [];

    public Task<bool> SwapAsync(StorageSwap swap) => _module.TryCallAsync<bool>(SWAP, swap.Key, swap.Expected, swap.Next);
}
