using System.Globalization;
using Hasana.Application.Filtering;
using Hasana.Domain.Projects;

namespace Hasana.Application.Search;

/// <summary>
///     Reads the operators typed in a search, such as <c>assignee:me</c>, their names and the values that need no lookup; <see cref="TypedConditions" /> says which
///     condition each stands for in a filter of tasks or of projects.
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

    /// <summary>The value of <see cref="SearchOperator.Is" /> for late projects.</summary>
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

    private static readonly Dictionary<string, RelativeDay> PERIODS = new()
    {
        ["today"] = RelativeDay.Today,
        ["yesterday"] = RelativeDay.Yesterday,
        ["tomorrow"] = RelativeDay.Tomorrow,
        ["this-week"] = RelativeDay.ThisWeek,
        ["last-week"] = RelativeDay.LastWeek,
        ["next-week"] = RelativeDay.NextWeek,
        ["this-month"] = RelativeDay.ThisMonth,
        ["last-month"] = RelativeDay.LastMonth,
        ["next-month"] = RelativeDay.NextMonth,
    };

    private static readonly Dictionary<string, FilterOf> FINDS = Enum.GetValues<FilterOf>().ToDictionary(Spelled, of => of);

    private static readonly Dictionary<string, ProjectKind> PROJECT_KINDS = Enum.GetValues<ProjectKind>().ToDictionary(Spelled, kind => kind);

    private static readonly Dictionary<string, StatusUpdateValue> STATUSES = Enum.GetValues<StatusUpdateValue>().ToDictionary(Spelled, value => value);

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

    /// <summary>The value that writes <paramref name="condition" /> as typed, such as <c>open</c>, <c>on-track</c> or <c>+3d</c>; null for a condition no operator writes.</summary>
    public static string? ValueOf(FilterCondition condition)
    {
        if (condition.Field is FilterField.Status or FilterField.Blocked or FilterField.Blocking or FilterField.ProjectCompleted or FilterField.ProjectLate)
            return TypedConditions.For(FilterFields.Of(condition.Field)).IsValueOf(condition);

        if (condition is { Field: FilterField.ProjectKind, Operator: FilterOperator.Is, Values: [{ } kind] })
            return PROJECT_KINDS.FirstOrDefault(value => value.Value.ToString() == kind).Key;

        if (condition.Field is FilterField.ProjectStatus)
            return condition is { Operator: FilterOperator.IsEmpty } ? NONE : condition is { Operator: FilterOperator.Is, Values: [{ } status] } ? STATUSES.FirstOrDefault(value => value.Value.ToString() == status).Key : null;

        if (condition.Field is not (FilterField.DueDate or FilterField.StartDate or FilterField.ProjectStartDate or FilterField.TargetFinish) || condition.Operator != FilterOperator.Is ||
            condition.Date is not { } date)
            return null;

        return date.Kind switch
        {
            RelativeDay.DaysAhead => $"{AHEAD_SIGN}{date.Count}{DAYS_SUFFIX}",
            RelativeDay.DaysAgo => $"{AGO_SIGN}{date.Count}{DAYS_SUFFIX}",
            RelativeDay.On => date.On?.ToString(ISO_DATE, CultureInfo.InvariantCulture),
            _ => PERIODS.FirstOrDefault(period => period.Value == date.Kind).Key,
        };
    }

    /// <summary>The value <see cref="SearchOperator.Find" /> is typed with for <paramref name="of" />.</summary>
    public static string FindValueOf(FilterOf of) => Spelled(of);

    /// <summary>The period a static value of a date operator names; null for any other.</summary>
    public static RelativeDay? PeriodOf(string value) => PERIODS.TryGetValue(value.ToLowerInvariant(), out RelativeDay period) ? period : null;

    /// <summary>The kind of filter a static value of <see cref="SearchOperator.Find" /> names; null for any other.</summary>
    public static FilterOf? FindOf(string value) => FINDS.TryGetValue(value.ToLowerInvariant(), out FilterOf of) ? of : null;

    /// <summary>The project kind a static value of <see cref="SearchOperator.Kind" /> names; null for any other.</summary>
    public static ProjectKind? ProjectKindOf(string value) => PROJECT_KINDS.TryGetValue(value.ToLowerInvariant(), out ProjectKind kind) ? kind : null;

    /// <summary>The Status update value a static value of <see cref="SearchOperator.Status" /> names; null for any other, <see cref="NONE" /> among them.</summary>
    public static StatusUpdateValue? StatusValueOf(string value) => STATUSES.TryGetValue(value.ToLowerInvariant(), out StatusUpdateValue status) ? status : null;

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

    /// <summary>The values of the switch, a date, a project kind or a Status update that need no lookup, in the order they are offered.</summary>
    internal static IReadOnlyList<string> ValuesOf(SearchOperator searchOperator) => searchOperator switch
    {
        SearchOperator.Find => FINDS.Keys.ToList(),
        SearchOperator.Kind => PROJECT_KINDS.Keys.ToList(),
        SearchOperator.Status => [.. STATUSES.Keys, NONE],
        _ => PERIODS.Keys.ToList(),
    };

    /// <summary>The condition on a date, project kind or Status update field that the lower-cased <paramref name="value" /> stands for; null for a value that stands for none.</summary>
    internal static FilterCondition? ConditionOf(FilterField field, string value)
    {
        if (field == FilterField.ProjectKind)
            return ProjectKindOf(value) is { } kind ? new FilterCondition { Field = field, Operator = FilterOperator.Is, Values = [kind.ToString()] } : null;

        if (field == FilterField.ProjectStatus && value == NONE)
            return new FilterCondition { Field = field, Operator = FilterOperator.IsEmpty };

        if (field == FilterField.ProjectStatus)
            return StatusValueOf(value) is { } status ? new FilterCondition { Field = field, Operator = FilterOperator.Is, Values = [status.ToString()] } : null;

        return DateOf(value) is { } date ? new FilterCondition { Field = field, Operator = FilterOperator.Is, Date = date } : null;
    }

    /// <summary><paramref name="text" /> with its words one space apart.</summary>
    internal static string Squeezed(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The typed spelling of <paramref name="value" />: its name in lower case, the words joined, such as <c>on-track</c>.</summary>
    private static string Spelled<T>(T value) where T : struct, Enum =>
        string.Concat(value.ToString().Select((letter, index) => index > 0 && char.IsUpper(letter) ? $"{WORD_JOINER}{char.ToLowerInvariant(letter)}" : char.ToLowerInvariant(letter).ToString()));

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

    private static FilterDate? DateOf(string value)
    {
        if (PeriodOf(value) is { } period)
            return new FilterDate { Kind = period };

        if (DateOnly.TryParseExact(value, ISO_DATE, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly day))
            return new FilterDate { Kind = RelativeDay.On, On = day };

        bool isCount = value.Length > 2 && value[0] is AHEAD_SIGN or AGO_SIGN && value.EndsWith(DAYS_SUFFIX, StringComparison.Ordinal)
                                       && int.TryParse(value[1..^1], NumberStyles.None, CultureInfo.InvariantCulture, out _);
        if (!isCount)
            return null;

        int count = Math.Min(int.Parse(value[1..^1], NumberStyles.None, CultureInfo.InvariantCulture), FilterDate.MAX_COUNT);
        return new FilterDate { Kind = value[0] == AHEAD_SIGN ? RelativeDay.DaysAhead : RelativeDay.DaysAgo, Count = count };
    }
}
