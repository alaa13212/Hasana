namespace Hasana.Domain.Reviews;

/// <summary>The Expected deliverables of a task as what more it takes over depends on them.</summary>
/// <param name="Kinds">The kinds that count for those it holds and for those it may take over, by their ids.</param>
/// <param name="CountingIds">The ids of <paramref name="Kinds" /> by those of the kinds they stand in for.</param>
public readonly record struct ExpectedList(IReadOnlyList<ExpectedDeliverableValues> Items, IReadOnlyDictionary<long, DeliverableKind> Kinds, IReadOnlyDictionary<long, long> CountingIds)
{
    /// <summary>What the list takes over of <paramref name="wanted" />: all it does not hold under the same name and kind, up to the most one task lists.</summary>
    public ExpectedAdditions AdditionsOf(IEnumerable<ExpectedDeliverableValues> wanted)
    {
        ExpectedList list = this;
        HashSet<(long?, string?)> known = Items.Select(item => list.KeyOf(item.Renewed(list.CountingIds))).ToHashSet();
        List<ExpectedDeliverableValues> missing = wanted.Select(item => item.Renewed(list.CountingIds)).Where(item => known.Add(list.KeyOf(item))).ToList();
        int room = Math.Max(ExpectedDeliverable.MAX_PER_TASK - Items.Count, 0);
        return new ExpectedAdditions(missing.Take(room).ToList(), missing.Count > room);
    }

    /// <summary>What <paramref name="item" />, whose kind counts, goes by.</summary>
    public ExpectedDeliverableName NameOf(ExpectedDeliverableValues item) =>
        ExpectedDeliverableName.Of(item.Name, item.KindId is { } kindId && Kinds.TryGetValue(kindId, out DeliverableKind? kind) ? (kind.Name, kind.Carries) : null);

    private (long?, string?) KeyOf(ExpectedDeliverableValues item) => (item.KindId, NameOf(item).Name?.ToUpperInvariant());
}
