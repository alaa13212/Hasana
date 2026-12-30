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
    ///     Whether <paramref name="next" />, written over <paramref name="previous" />, dropped any of the words this added that still stood there. A word that
    ///     still stands beside another added with it is not dropped.
    /// </summary>
    public bool IsLostBetween(string previous, string next, CancellationToken cancellationToken)
    {
        IReadOnlySet<string> dropped = previous.WordsRarerIn(next);
        if (dropped.Count == 0)
            return false;

        Dictionary<string, int> before = CountPieces(Before);
        Dictionary<string, int> standing = CountPieces(previous);
        Dictionary<string, int> kept = CountPieces(next);
        return AddedTogether(cancellationToken).Any(together =>
        {
            HashSet<string> keptBeside = together.Pairs().Where(pair => standing.ContainsKey(pair) && kept.GetValueOrDefault(pair) >= standing[pair]).SelectMany(pair => pair.Words()).ToHashSet();
            return together.Any(word => dropped.Contains(word) && standing[word] > before.GetValueOrDefault(word) && !keptBeside.Contains(word));
        });
    }

    /// <summary>How many times <paramref name="text" /> has each of its words and each two words next to each other.</summary>
    private static Dictionary<string, int> CountPieces(string text)
    {
        string[] words = text.Words();
        return words.Concat(words.Pairs()).CountBy(piece => piece).ToDictionary();
    }

    /// <summary>The words this added, those next to each other in one list.</summary>
    private List<List<string>> AddedTogether(CancellationToken cancellationToken)
    {
        string[] after = After.Words();
        Dictionary<string, int> ids = new();
        int[] beforeIds = Before.Words().Select(IdOf).ToArray();
        int[] afterIds = after.Select(IdOf).ToArray();
        List<List<string>> runs = [];
        int? last = null;
        foreach (int index in beforeIds.EditsTo(afterIds, cancellationToken).Where(edit => edit.Kind == ListEditKind.Add).Select(edit => edit.Index))
        {
            if (index != last + 1)
                runs.Add([]);

            runs[^1].Add(after[index]);
            last = index;
        }

        return runs;

        int IdOf(string word)
        {
            ids.TryAdd(word, ids.Count);
            return ids[word];
        }
    }
}
