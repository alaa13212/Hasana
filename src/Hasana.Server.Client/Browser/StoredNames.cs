namespace Hasana.Server.Client.Browser;

/// <summary>A set of names this browser keeps under <paramref name="key" />, such as the rows a person opened or the groups they folded.</summary>
/// <param name="storage">The browser's storage.</param>
/// <param name="key">What the set is stored under.</param>
public sealed class StoredNames(IBrowserStorage storage, string key)
{
    private const char SEPARATOR = ' ';

    private HashSet<string> _names = [];

    /// <summary>The names in the set.</summary>
    public IReadOnlyCollection<string> Names => _names;

    /// <summary>Whether <paramref name="name" /> is in the set.</summary>
    public bool Contains(string name) => _names.Contains(name);

    /// <summary>Reads the set the browser keeps.</summary>
    public async Task LoadAsync() =>
        _names = (await storage.GetAsync(key) ?? string.Empty).Split(SEPARATOR, StringSplitOptions.RemoveEmptyEntries).ToHashSet();

    /// <summary>Puts <paramref name="name" />, which holds no space, in the set, or takes it out, and keeps the set in the browser.</summary>
    public Task ToggleAsync(string name)
    {
        if (!_names.Remove(name))
            _names.Add(name);

        return SaveAsync();
    }

    /// <summary>Takes out of the set, here and in the browser, every name that <paramref name="isKept" /> does not hold for.</summary>
    public Task KeepAsync(Func<string, bool> isKept) => _names.RemoveWhere(name => !isKept(name)) == 0 ? Task.CompletedTask : SaveAsync();

    private Task SaveAsync() => storage.SetAsync(key, string.Join(SEPARATOR, _names));
}
