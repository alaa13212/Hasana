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

    /// <summary>Whether <paramref name="next" />, written over <paramref name="previous" />, dropped any of the words this added.</summary>
    public bool IsLostBetween(string previous, string next)
    {
        Dictionary<string, int> before = Before.CountWords();
        Dictionary<string, int> standing = previous.CountWords();
        Dictionary<string, int> kept = next.CountWords();
        return After.CountWords().Any(word => word.Value > before.GetValueOrDefault(word.Key) && kept.GetValueOrDefault(word.Key) < standing.GetValueOrDefault(word.Key));
    }
}
