using System.Globalization;
using Hasana.Application.Filtering;

namespace Hasana.Application.Search;

/// <summary>
///     Reads the operators typed in a search, such as <c>assignee:me</c>, their names and their values; <see cref="TypedConditions" /> says which condition each stands
///     for in a filter of tasks or of projects.
/// </summary>
public static class SearchOperators
{
    /// <summary>The value of <see cref="SearchOperator.Is" /> for tasks or projects still open.</summary>
    public const string OPEN = "open";

    /// <summary>The value of <see cref="SearchOperator.Is" /> for tasks that are done or projects that are completed.</summary>
    public const string DONE = "done";

    /// <summary>The value of <see cref="SearchOperator.Is" /> for Blocked tasks.</summary>
    public const string BLOCKED = "blocked";

    /// <summary>The value of <see cref="SearchOperator.Is" /> for Blocking tasks.</summary>
    public const string BLOCKING = "blocking";

    /// <summary>The value of <see cref="SearchOperator.Is" /> for Milestones.</summary>
    public const string MILESTONE = "milestone";

    /// <summary>The value of <see cref="SearchOperator.Is" /> for Outside requests.</summary>
    public const string OUTSIDE = "outside";

    /// <summary>The value of <see cref="SearchOperator.Is" /> for late tasks or projects.</summary>
    public const string LATE = "late";

    /// <summary>The value of <see cref="SearchOperator.Status" /> for projects with no Status update yet.</summary>
    public const string NONE = "none";

    private const char SEPARATOR = ':';
    private const char QUOTE = '"';
    private const string DAYS_SUFFIX = "d";
    private const string ISO_DATE = "yyyy-MM-dd";
    private const char AHEAD_SIGN = '+';
    private const char AGO_SIGN = '-';
    private const char WORD_JOINER = '-';

    /// <summary>Every operator.</summary>
    public static IReadOnlyList<SearchOperator> All { get; } = Enum.GetValues<SearchOperator>();

    /// <summary>The operators by their English names.</summary>
    public static IReadOnlyDictionary<string, SearchOperator> EnglishNames { get; } = NamesWith([]);

    /// <summary>The name that always works for <paramref name="searchOperator" />, in English.</summary>
    public static string EnglishNameOf(SearchOperator searchOperator) => searchOperator.ToString().ToLowerInvariant();

    /// <summary>The operators by name, case ignored: the English names and <paramref name="translated" />.</summary>
    public static IReadOnlyDictionary<string, SearchOperator> NamesWith(IEnumerable<KeyValuePair<string, SearchOperator>> translated)
    {
        Dictionary<string, SearchOperator> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (SearchOperator searchOperator in All)
            names[EnglishNameOf(searchOperator)] = searchOperator;

        foreach ((string name, SearchOperator searchOperator) in translated)
            names.TryAdd(name, searchOperator);

        return names;
    }

    /// <summary>What the value of <paramref name="searchOperator" /> names, the same in a filter of either kind; null when its values need no lookup.</summary>
    public static FilterValueType? NamedTypeOf(SearchOperator searchOperator) => TypedConditions.Tasks.NamedTypeOf(searchOperator) ?? TypedConditions.Projects.NamedTypeOf(searchOperator);

    /// <summary>The operators with their values found in <paramref name="text" />, in order; a value may be quoted to hold spaces.</summary>
    public static IReadOnlyList<SearchToken> Tokens(string text, IReadOnlyDictionary<string, SearchOperator> names)
    {
        List<SearchToken> tokens = new();
        int index = 0;
        while (index < text.Length)
        {
            if (char.IsWhiteSpace(text[index]))
            {
                index++;
                continue;
            }

            int nameEnd = index;
            while (nameEnd < text.Length && !char.IsWhiteSpace(text[nameEnd]) && text[nameEnd] != SEPARATOR)
                nameEnd++;

            if (nameEnd >= text.Length || text[nameEnd] != SEPARATOR || !names.TryGetValue(text[index..nameEnd], out SearchOperator found))
            {
                index = nameEnd == index ? index + 1 : nameEnd;
                continue;
            }

            (string value, int end) = ValueAt(text, nameEnd + 1);
            tokens.Add(new SearchToken(found, value, index, end - index));
            index = end;
        }

        return tokens;
    }

    /// <summary><paramref name="text" /> without <paramref name="token" /> and the extra spaces that leaves.</summary>
    public static string Without(string text, SearchToken token) => Squeezed(text.Remove(token.Start, token.Length));

    /// <summary><paramref name="text" /> with its words one space apart.</summary>
    internal static string Squeezed(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The typed spelling of <paramref name="value" />: its name in lower case, the words joined, such as <c>on-track</c>.</summary>
    internal static string Spelled<T>(T value) where T : struct, Enum =>
        string.Concat(value.ToString().Select((letter, index) => index > 0 && char.IsUpper(letter) ? $"{WORD_JOINER}{char.ToLowerInvariant(letter)}" : char.ToLowerInvariant(letter).ToString()));

    /// <summary>The value that writes <paramref name="date" />, a written date or a day count, such as <c>+3d</c>; null for a period or a date not written.</summary>
    internal static string? WrittenTextOf(FilterDate date) => date.Kind switch
    {
        RelativeDay.DaysAhead => $"{AHEAD_SIGN}{date.Count}{DAYS_SUFFIX}",
        RelativeDay.DaysAgo => $"{AGO_SIGN}{date.Count}{DAYS_SUFFIX}",
        RelativeDay.On => date.On?.ToString(ISO_DATE, CultureInfo.InvariantCulture),
        _ => null,
    };

    /// <summary>The written date or day count the lower-cased <paramref name="value" /> stands for; null for any other value.</summary>
    internal static FilterDate? WrittenDateOf(string value)
    {
        if (DateOnly.TryParseExact(value, ISO_DATE, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly day))
            return new FilterDate { Kind = RelativeDay.On, On = day };

        bool isCount = value.Length > 2 && value[0] is AHEAD_SIGN or AGO_SIGN && value.EndsWith(DAYS_SUFFIX, StringComparison.Ordinal)
                                       && int.TryParse(value[1..^1], NumberStyles.None, CultureInfo.InvariantCulture, out _);
        if (!isCount)
            return null;

        int count = Math.Min(int.Parse(value[1..^1], NumberStyles.None, CultureInfo.InvariantCulture), FilterDate.MAX_COUNT);
        return new FilterDate { Kind = value[0] == AHEAD_SIGN ? RelativeDay.DaysAhead : RelativeDay.DaysAgo, Count = count };
    }

    private static (string Value, int End) ValueAt(string text, int start)
    {
        if (start < text.Length && text[start] == QUOTE)
        {
            int close = text.IndexOf(QUOTE, start + 1);
            return close < 0 ? (text[(start + 1)..], text.Length) : (text[(start + 1)..close], close + 1);
        }

        int end = start;
        while (end < text.Length && !char.IsWhiteSpace(text[end]))
            end++;

        return (text[start..end], end);
    }
}
