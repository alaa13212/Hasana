namespace Hasana.Server.Client.Components;

/// <summary>The order lists showed their options in, which they keep while the options change, one no longer offered included.</summary>
public sealed class ListedOrder
{
    private readonly Dictionary<string, List<FilterValueOption>> _shown = new();

    /// <summary>Whether <paramref name="list" /> has shown the option of <paramref name="key" />.</summary>
    public bool HasShown(string list, string key) => _shown.TryGetValue(list, out List<FilterValueOption>? shown) && shown.Exists(option => option.Key == key);

    /// <summary>The <paramref name="options" /> of <paramref name="list" /> and those it showed before, the latter where they stood and the others after them.</summary>
    public IReadOnlyList<FilterValueOption> Keep(string list, IReadOnlyList<FilterValueOption> options)
    {
        Dictionary<string, FilterValueOption> byKey = options.DistinctBy(option => option.Key).ToDictionary(option => option.Key);
        List<FilterValueOption> before = _shown.GetValueOrDefault(list) ?? [];
        HashSet<string> known = before.Select(option => option.Key).ToHashSet();
        List<FilterValueOption> kept = [.. before.Select(option => byKey.GetValueOrDefault(option.Key) ?? option), .. byKey.Values.Where(option => !known.Contains(option.Key))];
        _shown[list] = kept;
        return kept;
    }
}
