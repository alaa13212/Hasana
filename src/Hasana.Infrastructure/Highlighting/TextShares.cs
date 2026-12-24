namespace Hasana.Infrastructure.Highlighting;

/// <summary>The share each person with work in the workshop has of each kind of place.</summary>
internal sealed class TextShares
{
    /// <summary>How many places of a kind one person may hold at once.</summary>
    private const int PLACES = 2;

    /// <summary>How much work of one person may wait for each kind of place.</summary>
    private const int MAX_WAITING = 10;

    private readonly Lock _lock = new();
    private readonly Dictionary<TextAsker, TextShare> _shares = new();

    /// <summary>The share of <paramref name="asker" /> with one more piece of work counted in it; null when too much of it waits already.</summary>
    public TextShare? TryJoin(TextAsker asker)
    {
        if (asker.PersonId is null)
            return new TextShare(1);

        lock (_lock)
        {
            if (!_shares.TryGetValue(asker, out TextShare? share))
                _shares[asker] = share = new TextShare(PLACES);

            if (share.Count >= PLACES + MAX_WAITING)
                return null;

            share.Count++;
            return share;
        }
    }

    /// <summary>Counts one piece of work of <paramref name="asker" /> out of the share it joined.</summary>
    public void Leave(TextAsker asker)
    {
        if (asker.PersonId is null)
            return;

        lock (_lock)
        {
            TextShare share = _shares[asker];
            share.Count--;
            if (share.Count > 0)
                return;

            _shares.Remove(asker);
            share.Dispose();
        }
    }
}
