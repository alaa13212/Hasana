using Hasana.Application.Palette;
using Hasana.Domain.Comments;
using Hasana.Domain.Search;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Palette;

/// <summary>Orders entries of the Command palette by how well they match typed words, as the server says of what it found and by their names for the others.</summary>
public static class PaletteMatch
{
    /// <summary>The heading the best match stands under.</summary>
    public const string BEST_KEY = "PaletteBest";

    private const string WORD_START = " ";
    private const int MIN_PART_LENGTH = 3;

    /// <summary>
    ///     Those of <paramref name="groups" /> with entries that match <paramref name="query" />, each with its best first and no more than a group holds, in the order of their best entry:
    ///     by <see cref="PaletteRank" />, then open before closed, pinned before not, items before pages, pages before actions, and by name.
    /// </summary>
    public static IReadOnlyList<PaletteGroup> Matching(IEnumerable<PaletteGroup> groups, PaletteQuery query)
    {
        IReadOnlyList<SearchTerm> terms = SearchFolding.SearchTerms(query.Text);
        if (terms.Count == 0)
            return [];

        return groups.SelectMany(group => group.Entries.Select(entry => (Group: group, Entry: entry, Match: MatchOf(entry, terms))))
            .Where(found => found.Match is not null)
            .OrderBy(found => PaletteRank.Of(found.Match!.Value, IsAmong(query.Opened, found.Entry.Item)))
            .ThenBy(found => found.Entry.Item is { IsClosed: true })
            .ThenBy(found => found.Entry.Item is not { IsPinned: true })
            .ThenBy(found => found.Entry.Item is null)
            .ThenBy(found => !found.Entry.IsPage)
            .ThenBy(found => found.Entry.Names[0], StringComparer.CurrentCultureIgnoreCase)
            .GroupBy(found => found.Group, found => found.Entry)
            .Select(group => group.Key with { Entries = group.Take(PaletteForm.MAX_COUNT).ToList() }).ToList();
    }

    /// <summary><paramref name="matching" />, in the order <see cref="Matching" /> gives them, with the first entry of all alone on top as the best match.</summary>
    public static IReadOnlyList<PaletteGroup> WithBestOnTop(IReadOnlyList<PaletteGroup> matching)
    {
        if (matching.Count == 0)
            return matching;

        PaletteGroup first = matching[0];
        IEnumerable<PaletteGroup> others = matching.Skip(1);
        return [new PaletteGroup(BEST_KEY, [first.Entries[0]]), .. first.Entries.Count == 1 ? others : others.Prepend(first with { Entries = first.Entries.Skip(1).ToList() })];
    }

    private static bool IsAmong(IReadOnlyList<MentionLink> opened, PaletteItem? item) => item switch
    {
        { Kind: PaletteKind.Task } => opened.Contains(new MentionLink(MentionKind.Task, item.Id)),
        { Kind: PaletteKind.Project } => opened.Contains(new MentionLink(MentionKind.Project, item.Id)),
        _ => false,
    };

    /// <summary>How well <paramref name="entry" /> matches, as the server says or by the best of its names; null when it does not.</summary>
    private static NameMatch? MatchOf(PaletteEntry entry, IReadOnlyList<SearchTerm> terms) => entry.Item?.Match ?? entry.Names.Min(name => MatchOf(name, terms));

    private static NameMatch? MatchOf(string name, IReadOnlyList<SearchTerm> terms)
    {
        string typed = WordsOf(terms);
        string words = WordsOf(SearchFolding.Terms(name));
        if (words.StartsWithWords(typed))
            return words.Length == typed.Length ? NameMatch.Whole : NameMatch.Start;

        string starts = WORD_START + SearchFolding.Index(name);
        if (starts.HoldsWords(WORD_START + typed))
            return NameMatch.Word;

        return terms.All(term => term.Variants.Any(variant => starts.HoldsWords(variant.Length < MIN_PART_LENGTH ? WORD_START + variant : variant))) ? NameMatch.Part : null;
    }

    private static string WordsOf(IEnumerable<SearchTerm> terms) => string.Join(WORD_START, terms.Select(term => term.Variants[0]));
}
