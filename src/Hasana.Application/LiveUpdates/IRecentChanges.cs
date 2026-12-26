namespace Hasana.Application.LiveUpdates;

/// <summary>The live updates sent a short while ago.</summary>
public interface IRecentChanges
{
    /// <summary>Remembers that a live update names each of <paramref name="items" /> now.</summary>
    void Remember(IReadOnlyList<LiveItem> items);

    /// <summary>Those of <paramref name="items" /> that a live update may have named within the last <paramref name="period" />: all of them when that is not known.</summary>
    IReadOnlyList<LiveItem> NamedWithin(TimeSpan period, IReadOnlyCollection<LiveItem> items);
}
