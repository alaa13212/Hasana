namespace Hasana.Server.Client.Components;

/// <summary>The options a picker lifts out of their groups into one of recent picks while nothing is searched for.</summary>
public sealed record PickerRecents<TValue>
{
    /// <summary>The recent picks, latest first; those the picker does not offer are left out.</summary>
    public required IReadOnlyList<TValue> Picks { get; init; }

    /// <summary>The words above the recent picks.</summary>
    public required string Heading { get; init; }

    /// <summary>What options that stand for the same thing share; a recent pick is listed instead of every other option with its key.</summary>
    public required Func<TValue, long?> DuplicateKeyOf { get; init; }

    /// <summary>Whether an option stays above the recent picks.</summary>
    public required Func<TValue, bool> IsLeading { get; init; }

    /// <summary>The words above the other options that have no group of their own; null for none.</summary>
    public string? RestHeading { get; init; }

    /// <summary>The words after a recent pick's own; null for none.</summary>
    public Func<TValue, string?>? Note { get; init; }

    /// <summary>
    ///     The leading options, the recent picks, then the rest under <paramref name="groupText" /> without duplicates of the picks;
    ///     every option under its group when none of the picks is offered.
    /// </summary>
    public IReadOnlyList<PickerPlace> Arrange(IReadOnlyList<TValue> items, Func<TValue, string?>? groupText)
    {
        List<TValue> offered = items.ToList();
        int[] recent = Picks.Select(pick => offered.IndexOf(pick)).Where(index => index >= 0).ToArray();
        if (recent.Length == 0)
            return offered.Select((item, index) => new PickerPlace(index, groupText?.Invoke(item))).ToList();

        HashSet<long?> listed = recent.Select(index => DuplicateKeyOf(offered[index])).ToHashSet();
        ILookup<bool, int> others = Enumerable.Range(0, offered.Count).Where(index => !listed.Contains(DuplicateKeyOf(offered[index]))).ToLookup(index => IsLeading(offered[index]));
        return
        [
            .. others[true].Select(index => new PickerPlace(index, null)),
            .. recent.Select(index => new PickerPlace(index, Heading, Note?.Invoke(offered[index])) { IsRecent = true }),
            .. others[false].Select(index => new PickerPlace(index, groupText?.Invoke(offered[index]) ?? RestHeading)),
        ];
    }
}
