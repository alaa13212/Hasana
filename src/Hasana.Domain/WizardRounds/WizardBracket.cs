namespace Hasana.Domain.WizardRounds;

/// <summary>How far a bracket is played: its options meet in pairs, and the winners again, until one is left.</summary>
public sealed class WizardBracket
{
    private readonly List<WizardMatch> _played = [];

    /// <summary>The matches played, in order.</summary>
    public IReadOnlyList<WizardMatch> Played => _played;

    /// <summary>The two options that meet next; null once one is left.</summary>
    public (string First, string Second)? Next { get; private set; }

    /// <summary>The round of the match to play next, or of the last one, counting from 1.</summary>
    public int Round { get; private set; } = 1;

    /// <summary>How many rounds there are.</summary>
    public int Rounds { get; }

    /// <summary>How many matches there are.</summary>
    public int Matches { get; }

    /// <summary>The option left at the end; null until then.</summary>
    public string? Winner { get; private set; }

    private WizardBracket(int count)
    {
        Matches = count - 1;
        while (1 << Rounds < count)
            Rounds++;
    }

    /// <summary>
    ///     Plays the bracket of <paramref name="options" /> as far as <paramref name="winners" />, those of its matches in order, go; null when one of them
    ///     was not in its match. The first options skip the first round when their number is not a power of two, and each meets one of its winners.
    /// </summary>
    public static WizardBracket? Play(IReadOnlyList<WizardOption> options, IReadOnlyList<string> winners)
    {
        WizardBracket bracket = new(options.Count);
        List<string> labels = options.Select(option => option.Label).ToList();
        int skipping = (1 << bracket.Rounds) - labels.Count;
        Queue<string> left = new(winners);
        List<string>? won = bracket.PlayRound(labels.Skip(skipping).ToList(), left);
        List<string> standing = won is null ? [] : Alternate(labels.Take(skipping).ToList(), won);
        while (won is not null && standing.Count > 1)
        {
            bracket.Round++;
            won = bracket.PlayRound(standing, left);
            standing = won ?? [];
        }

        bracket.Winner = standing.SingleOrDefault();
        return left.Count == 0 ? bracket : null;
    }

    /// <summary>Plays the round in which <paramref name="standing" /> meet two by two and takes its winners from <paramref name="left" />; null when it is not played to its end.</summary>
    private List<string>? PlayRound(List<string> standing, Queue<string> left)
    {
        List<string> won = new();
        foreach (string[] pair in standing.Chunk(2))
        {
            if (!left.TryPeek(out string? winner) || !pair.Contains(winner))
            {
                Next = (pair[0], pair[1]);
                return null;
            }

            won.Add(left.Dequeue());
            _played.Add(new WizardMatch(Round, pair[0], pair[1], winner));
        }

        return won;
    }

    /// <summary>One of <paramref name="first" />, one of <paramref name="second" /> and so on, then what is left of the longer.</summary>
    private static List<string> Alternate(List<string> first, List<string> second)
    {
        int both = Math.Min(first.Count, second.Count);
        return [.. first.Zip(second, (one, other) => new[] { one, other }).SelectMany(pair => pair), .. first.Skip(both), .. second.Skip(both)];
    }
}
