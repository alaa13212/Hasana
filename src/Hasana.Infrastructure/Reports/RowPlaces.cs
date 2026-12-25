using Hasana.Application.Reports;

namespace Hasana.Infrastructure.Reports;

/// <summary>Which rows each item, a task or an ask, stands in.</summary>
internal sealed class RowPlaces
{
    private readonly ILookup<long, FoundRow> _found;
    private readonly Dictionary<ReportRowKey, FoundRow> _named;
    private readonly IReadOnlySet<long> _privateIds;

    /// <summary>Places items by <paramref name="found" />, where those with <paramref name="privateIds" /> are listed in no project the caller may read.</summary>
    public RowPlaces(IReadOnlyCollection<FoundRow> found, IReadOnlySet<long> privateIds)
    {
        _found = found.ToLookup(row => row.ItemId);
        _named = found.Where(row => row.IsReadable).GroupBy(row => row.Key.Folded).ToDictionary(group => group.Key, group => group.MinBy(row => row.Name ?? row.Key.Option, StringComparer.Ordinal));
        _privateIds = privateIds;
    }

    /// <summary>
    ///     The keys of the rows of the item with <paramref name="itemId" />: each it may be read under, also elsewhere; the private one for what a private task has besides;
    ///     and the one for none when nothing is left.
    /// </summary>
    public IReadOnlyList<ReportRowKey> Of(long itemId)
    {
        bool isPrivate = _privateIds.Contains(itemId);
        List<ReportRowKey> keys = _found[itemId].Where(row => row.IsReadable || isPrivate)
            .Select(row => _named.ContainsKey(row.Key.Folded) ? row.Key.Folded : ReportRowKey.PRIVATE)
            .Distinct().ToList();
        return keys.Count == 0 ? [ReportRowKey.NONE] : keys;
    }

    /// <summary>The key of the row of <paramref name="folded" /> as it is shown, and its name.</summary>
    public (ReportRowKey Key, string? Name) Shown(ReportRowKey folded) => _named.TryGetValue(folded, out FoundRow row) ? (row.Key, row.Name) : (folded, null);
}
