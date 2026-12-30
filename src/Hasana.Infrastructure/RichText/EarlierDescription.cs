using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.RichText;

/// <summary>What somebody made a description say, and what it said before.</summary>
internal sealed record EarlierDescription
{
    /// <summary>The id of the person who wrote it; null for nobody.</summary>
    public required long? WriterId { get; init; }

    /// <summary>Which writing of the description <see cref="After" /> is.</summary>
    public required int Version { get; init; }

    public required string Before { get; init; }

    public required string After { get; init; }

    /// <summary>
    ///     Whether <paramref name="next" />, written over <paramref name="previous" />, dropped any of the words this added that still stood there. One word left of
    ///     several added together does not stand.
    /// </summary>
    public bool IsLostBetween(string previous, string next, CancellationToken cancellationToken)
    {
        IReadOnlySet<string> dropped = previous.WordsRarerIn(next);
        if (dropped.Count == 0)
            return false;

        Dictionary<string, int> before = CountPieces(Before);
        Dictionary<string, int> standing = CountPieces(previous);
        Dictionary<string, int> kept = CountPieces(next);
        return AddedPieces(cancellationToken).Any(piece => standing.GetValueOrDefault(piece) > before.GetValueOrDefault(piece)
                                                           && standing.GetValueOrDefault(piece) > kept.GetValueOrDefault(piece)
                                                           && piece.Words().Any(dropped.Contains));
    }

    /// <summary>How many times <paramref name="text" /> has each of its words and each two words next to each other.</summary>
    private static Dictionary<string, int> CountPieces(string text)
    {
        string[] words = text.Words();
        return words.Concat(words.Pairs()).CountBy(piece => piece).ToDictionary();
    }

    /// <summary>What this added: each word added alone, and each two next to each other of those added together.</summary>
    private IEnumerable<string> AddedPieces(CancellationToken cancellationToken)
    {
        string[] after = After.Words();
        Dictionary<string, int> ids = new();
        int[] beforeIds = Before.Words().Select(IdOf).ToArray();
        int[] afterIds = after.Select(IdOf).ToArray();
        List<string> together = [];
        int last = 0;
        foreach (int index in beforeIds.EditsTo(afterIds, cancellationToken).Where(edit => edit.Kind == ListEditKind.Add).Select(edit => edit.Index))
        {
            if (together.Count > 0 && index != last + 1)
            {
                foreach (string piece in PiecesOf(together))
                    yield return piece;

                together = [];
            }

            together.Add(after[index]);
            last = index;
        }

        foreach (string piece in PiecesOf(together))
            yield return piece;

        int IdOf(string word)
        {
            ids.TryAdd(word, ids.Count);
            return ids[word];
        }
    }

    private static IEnumerable<string> PiecesOf(List<string> together) => together.Count == 1 ? together : together.Pairs();
}
