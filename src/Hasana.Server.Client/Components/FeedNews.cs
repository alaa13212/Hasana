namespace Hasana.Server.Client.Components;

/// <summary>Which entries of a feed are new to a person: the first, and how many they have not come to.</summary>
/// <param name="FirstUnreached">The first new entry that they have not come to; null for none.</param>
public sealed record FeedNews(FeedEntry? First, FeedEntry? FirstUnreached, int UnreachedCount)
{
    /// <summary>Nothing new.</summary>
    public static readonly FeedNews NONE = new(null, null, 0);

    /// <summary>The news among <paramref name="shown" />, in order, for the person of <paramref name="sight" />, whose own entries are never new.</summary>
    public static FeedNews Of(IReadOnlyList<FeedEntry> shown, FeedSight sight)
    {
        if (sight.SeenUntil is not { } seenUntil)
            return NONE;

        List<FeedEntry> news = shown.Where(entry => entry.At > seenUntil && !entry.IsBy(sight.PersonId)).ToList();
        List<FeedEntry> unreached = news.Where(entry => sight.ReachedUntil is not { } reached || entry.At > reached).ToList();
        return new FeedNews(news.FirstOrDefault(), unreached.FirstOrDefault(), unreached.Count);
    }
}
