using Hasana.Server.Client.Browser;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Offline;

/// <summary><see cref="IBrowserCopies" /> over <c>js/copies.js</c>.</summary>
internal sealed class BrowserCopies(IJSRuntime js) : IBrowserCopies
{
    private const string MODULE = "./js/copies.js";
    private const string FIND = "find";
    private const string FIND_COPY = "findCopy";
    private const string LABELS = "labels";
    private const string KEEP = "keep";
    private const string MARK = "mark";
    private const string LIST = "list";
    private const string REMOVE = "remove";
    private const string CLEAR = "clear";

    private readonly ScriptModule _module = new(js, MODULE);

    public Task<string?> GetAsync(string key) => _module.TryCallAsync<string>(FIND, key);

    public Task<KeptCopy?> GetCopyAsync(string key) => _module.TryCallAsync<KeptCopy>(FIND_COPY, key);

    public async Task<IReadOnlyList<string?>> GetLabelsAsync(IReadOnlyList<string> keys) => await _module.TryCallAsync<string?[]>(LABELS, keys) ?? [];

    public Task SetAsync(OwnedCopy copy) => _module.TryCallAsync<object>(KEEP, copy);

    public Task MarkAsync(string key, string text) => _module.TryCallAsync<object>(MARK, key, text);

    public async Task<IReadOnlyList<string>> ListAsync() => await _module.TryCallAsync<string[]>(LIST) ?? [];

    public Task RemoveAsync(IReadOnlyList<string> keys) => _module.TryCallAsync<object>(REMOVE, keys);

    public Task ClearAsync() => _module.TryCallAsync<object>(CLEAR);
}
