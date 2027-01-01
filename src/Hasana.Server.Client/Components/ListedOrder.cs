namespace Hasana.Server.Client.Components;

/// <summary>The order lists showed their items in, which they keep while the items change.</summary>
public sealed class ListedOrder
{
    private readonly Dictionary<string, List<string>> _keys = new();

    /// <summary>Whether <paramref name="list" /> has shown the item of <paramref name="key" />.</summary>
    public bool HasShown(string list, string key) => _keys.TryGetValue(list, out List<string>? shown) && shown.Contains(key);

    /// <summary>The <paramref name="options" /> of <paramref name="list" />, those it showed before where they stood and the others after them.</summary>
    public IReadOnlyList<FilterValueOption> Keep(string list, IReadOnlyList<FilterValueOption> options)
    {
        if (!_keys.TryGetValue(list, out List<string>? shown))
            _keys[list] = shown = [];

        HashSet<string> known = [.. shown];
        shown.AddRange(options.Select(option => option.Key).Where(known.Add));
        Dictionary<string, FilterValueOption> byKey = options.DistinctBy(option => option.Key).ToDictionary(option => option.Key);
        return shown.Select(byKey.GetValueOrDefault).OfType<FilterValueOption>().ToList();
    }
}
