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

    /// <summary>The value for tasks or projects that have none of what an operator names, such as no assignee or no status.</summary>
    public const string NONE = "none";

    private const char SEPARATOR = ':';
    private const char QUOTE = '"';
    private const string DAYS_SUFFIX = "d";
    private const string ISO_DATE = "yyyy-MM-dd";
    private const char AHEAD_SIGN = '+';
    private const char AGO_SIGN = '-';
    private const char WORD_JOINER = '-';
    private const string NEXT_PREFIX = "next-";
    private const string LAST_PREFIX = "last-";
    private const string SPAN_MARK = "..";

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

    /// <summary>The value that writes <paramref name="date" />, a written date, a day count, such as <c>+3d</c>, or a span, such as <c>next-14d</c> or <c>2027-01-01..2027-01-31</c>; null for a period or a date not written.</summary>
    internal static string? WrittenTextOf(FilterDate date) => date.Kind switch
    {
        RelativeDay.DaysAhead => $"{AHEAD_SIGN}{date.Count}{DAYS_SUFFIX}",
        RelativeDay.DaysAgo => $"{AGO_SIGN}{date.Count}{DAYS_SUFFIX}",
        RelativeDay.NextDays => $"{NEXT_PREFIX}{date.Count}{DAYS_SUFFIX}",
        RelativeDay.LastDays => $"{LAST_PREFIX}{date.Count}{DAYS_SUFFIX}",
        RelativeDay.On => Written(date.On),
        RelativeDay.Between when !date.IsUnwritten => $"{Written(date.From)}{SPAN_MARK}{Written(date.To)}",
        _ => null,
    };

    /// <summary>The written date, day count or span of days the lower-cased <paramref name="value" /> stands for; null for any other value.</summary>
    internal static FilterDate? WrittenDateOf(string value)
    {
        if (ReadDate(value) is { } day)
            return new FilterDate { Kind = RelativeDay.On, On = day };

        int mark = value.IndexOf(SPAN_MARK, StringComparison.Ordinal);
        return mark < 0 ? CountedDateOf(value) : SpanOf(value[..mark], value[(mark + SPAN_MARK.Length)..]);
    }

    /// <summary>The span from one written date to another, either left empty for an open end; null for dates that cannot be read or are the wrong way round.</summary>
    private static FilterDate? SpanOf(string from, string to)
    {
        FilterDate span = new() { Kind = RelativeDay.Between, From = ReadDate(from), To = ReadDate(to) };
        bool isRead = (from.Length == 0 || span.From is not null) && (to.Length == 0 || span.To is not null);
        return isRead && span is { IsUnwritten: false, IsBackwards: false } ? span : null;
    }

    private static FilterDate? CountedDateOf(string value)
    {
        (string prefix, RelativeDay kind)[] counted =
        [
            (AHEAD_SIGN.ToString(), RelativeDay.DaysAhead), (AGO_SIGN.ToString(), RelativeDay.DaysAgo), (NEXT_PREFIX, RelativeDay.NextDays), (LAST_PREFIX, RelativeDay.LastDays),
        ];
        foreach ((string prefix, RelativeDay kind) in counted)
        {
            if (!value.StartsWith(prefix, StringComparison.Ordinal) || !value.EndsWith(DAYS_SUFFIX, StringComparison.Ordinal) || value.Length <= prefix.Length + DAYS_SUFFIX.Length)
                continue;

            if (int.TryParse(value.AsSpan(prefix.Length, value.Length - prefix.Length - DAYS_SUFFIX.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int count))
                return new FilterDate { Kind = kind, Count = Math.Min(count, FilterDate.MAX_COUNT) };
        }

        return null;
    }

    private static string? Written(DateOnly? day) => day?.ToString(ISO_DATE, CultureInfo.InvariantCulture);

    private static DateOnly? ReadDate(string text) =>
        DateOnly.TryParseExact(text, ISO_DATE, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly day) ? day : null;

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
