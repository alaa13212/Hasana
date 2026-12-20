using System.Globalization;
using Hasana.Application.Filtering;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Search;

/// <summary>Reads the operators typed in a search, such as <c>assignee:me</c>, and says which filter condition each stands for.</summary>
public static class SearchOperators
{
    /// <summary>The value of <see cref="SearchOperator.Is" /> for tasks still open.</summary>
    public const string OPEN = "open";

    /// <summary>The value of <see cref="SearchOperator.Is" /> for tasks that are done.</summary>
    public const string DONE = "done";

    /// <summary>The value of <see cref="SearchOperator.Is" /> for Blocked tasks.</summary>
    public const string BLOCKED = "blocked";

    /// <summary>The value of <see cref="SearchOperator.Is" /> for Blocking tasks.</summary>
    public const string BLOCKING = "blocking";

    /// <summary>The value of <see cref="SearchOperator.Is" /> for Milestones.</summary>
    public const string MILESTONE = "milestone";

    private const char SEPARATOR = ':';
    private const char QUOTE = '"';
    private const string DAYS_SUFFIX = "d";
    private const string ISO_DATE = "yyyy-MM-dd";
    private const char AHEAD_SIGN = '+';
    private const char AGO_SIGN = '-';

    private static readonly WorkStatus[] OPEN_STATUSES_EXCLUDED = [WorkStatus.Done, WorkStatus.Approved, WorkStatus.Rejected];
    private static readonly WorkStatus[] DONE_STATUSES = [WorkStatus.Done, WorkStatus.Approved];

    private static readonly Dictionary<string, Func<FilterCondition>> IS_CONDITIONS = new()
    {
        [OPEN] = () => new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.IsNot, Values = OPEN_STATUSES_EXCLUDED.Select(status => status.ToString()).ToList() },
        [DONE] = () => new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.Is, Values = DONE_STATUSES.Select(status => status.ToString()).ToList() },
        [BLOCKED] = () => new FilterCondition { Field = FilterField.Blocked, Operator = FilterOperator.Is },
        [BLOCKING] = () => new FilterCondition { Field = FilterField.Blocking, Operator = FilterOperator.Is },
        [MILESTONE] = () => new FilterCondition { Field = FilterField.Milestone, Operator = FilterOperator.Is },
    };

    private static readonly Dictionary<SearchOperator, OperatorKind> KINDS = new()
    {
        [SearchOperator.Assignee] = new(FilterField.Assignee, FilterValueType.Person),
        [SearchOperator.Requester] = new(FilterField.Requester, FilterValueType.Person),
        [SearchOperator.Follower] = new(FilterField.Follower, FilterValueType.Person),
        [SearchOperator.Reviewer] = new(FilterField.Reviewer, FilterValueType.Person),
        [SearchOperator.Team] = new(FilterField.AssigneeTeam, FilterValueType.Team),
        [SearchOperator.Project] = new(FilterField.Project, FilterValueType.Project),
        [SearchOperator.Section] = new(FilterField.Section, FilterValueType.Section),
        [SearchOperator.Tag] = new(FilterField.Tag, FilterValueType.Tag),
        [SearchOperator.Due] = new(FilterField.DueDate, null),
        [SearchOperator.Start] = new(FilterField.StartDate, null),
        [SearchOperator.Related] = new(FilterField.RelatedTo, FilterValueType.Task),
    };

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

    /// <summary>The filter field the operator tests; null for an operator that names more than one.</summary>
    public static FilterField? FieldOf(SearchOperator searchOperator) => KINDS.TryGetValue(searchOperator, out OperatorKind kind) ? kind.Field : null;

    /// <summary>What the value of <paramref name="searchOperator" /> names, or null when it is one of <see cref="StaticValuesOf" />.</summary>
    public static FilterValueType? NamedTypeOf(SearchOperator searchOperator) => KINDS.TryGetValue(searchOperator, out OperatorKind kind) ? kind.Named : null;

    /// <summary>The values that need no lookup: those of <see cref="SearchOperator.Is" />, <see cref="SearchOperator.Due" /> and <see cref="SearchOperator.Start" />, and <see cref="FilterValues.ME" /> for people and teams.</summary>
    public static IReadOnlyList<string> StaticValuesOf(SearchOperator searchOperator) => searchOperator switch
    {
        SearchOperator.Is => IS_CONDITIONS.Keys.ToList(),
        SearchOperator.Due or SearchOperator.Start => PERIODS.Keys.ToList(),
        _ when NamedTypeOf(searchOperator) is FilterValueType.Person or FilterValueType.Team => [FilterValues.ME],
        _ => [],
    };

    /// <summary>The value that writes <paramref name="condition" /> as typed, such as <c>open</c> or <c>+3d</c>; null for a condition no operator writes.</summary>
    public static string? ValueOf(FilterCondition condition)
    {
        if (condition.Field is FilterField.Status or FilterField.Blocked or FilterField.Blocking or FilterField.Milestone)
            return IS_CONDITIONS.Keys.FirstOrDefault(value => IsSame(IsCondition(value)!, condition));

        if (condition.Field is not (FilterField.DueDate or FilterField.StartDate) || condition.Operator != FilterOperator.Is || condition.Date is not { } date)
            return null;

        return date.Kind switch
        {
            RelativeDay.DaysAhead => $"{AHEAD_SIGN}{date.Count}{DAYS_SUFFIX}",
            RelativeDay.DaysAgo => $"{AGO_SIGN}{date.Count}{DAYS_SUFFIX}",
            RelativeDay.On => date.On?.ToString(ISO_DATE, CultureInfo.InvariantCulture),
            _ => PERIODS.FirstOrDefault(period => period.Value == date.Kind).Key,
        };
    }

    /// <summary>The period a static value of a date operator names; null for any other.</summary>
    public static RelativeDay? PeriodOf(string value) => PERIODS.TryGetValue(value.ToLowerInvariant(), out RelativeDay period) ? period : null;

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

    /// <summary>The condition a value that needs no lookup stands for; null for a value that is not one of <see cref="StaticValuesOf" />, a date or a day count.</summary>
    public static FilterCondition? ConditionOf(SearchOperator searchOperator, string value)
    {
        string text = value.ToLowerInvariant();
        if (searchOperator == SearchOperator.Is)
            return IsCondition(text);

        if (searchOperator is SearchOperator.Due or SearchOperator.Start)
            return DateCondition(FieldOf(searchOperator)!.Value, text);

        return text == FilterValues.ME && NamedTypeOf(searchOperator) is FilterValueType.Person or FilterValueType.Team ? NamedCondition(searchOperator, FilterValues.ME) : null;
    }

    /// <summary>The condition for the person, team, project, section, tag or task with <paramref name="id" />.</summary>
    public static FilterCondition ConditionOf(SearchOperator searchOperator, long id) => NamedCondition(searchOperator, id.ToString(CultureInfo.InvariantCulture));

    /// <summary>Splits <paramref name="text" /> into its words and the conditions of every operator whose value needs no lookup; any other stays in the words.</summary>
    public static SearchTyped Extract(string text, IReadOnlyDictionary<string, SearchOperator> names) => Split(new Tokenized(text, Tokens(text, names), text.Length + 1));

    /// <summary>Like <see cref="Extract" />, but the token the text ends with stays in the words.</summary>
    public static SearchTyped ExtractSettled(string text, IReadOnlyDictionary<string, SearchOperator> names) => Split(new Tokenized(text, Tokens(text, names), text.Length));

    /// <summary><paramref name="text" /> without <paramref name="token" /> and the extra spaces that leaves.</summary>
    public static string Without(string text, SearchToken token) => Squeezed(text.Remove(token.Start, token.Length));

    private static SearchTyped Split(Tokenized typed)
    {
        List<FilterCondition> conditions = new();
        List<SearchToken> taken = new();
        foreach (SearchToken token in typed.Found.Where(token => token.End < typed.SettledEnd))
        {
            if (ConditionOf(token.Operator, token.Value) is not { } condition)
                continue;

            conditions.Add(condition);
            taken.Add(token);
        }

        string words = taken.AsEnumerable().Reverse().Aggregate(typed.Text, (rest, token) => rest.Remove(token.Start, token.Length));
        return new SearchTyped(Squeezed(words), conditions);
    }

    private static string Squeezed(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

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

    private static bool IsSame(FilterCondition first, FilterCondition second) => first.Field == second.Field && first.Operator == second.Operator && first.IsNo == second.IsNo && first.Values.SequenceEqual(second.Values);

    private static FilterCondition NamedCondition(SearchOperator searchOperator, string value) =>
        new() { Field = FieldOf(searchOperator)!.Value, Operator = FilterOperator.Is, Values = [value] };

    private static FilterCondition? IsCondition(string value) => IS_CONDITIONS.TryGetValue(value, out Func<FilterCondition>? make) ? make() : null;

    private static FilterCondition? DateCondition(FilterField field, string value)
    {
        FilterDate? date = DateOf(value);
        return date is null ? null : new FilterCondition { Field = field, Operator = FilterOperator.Is, Date = date };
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

    /// <summary>The filter field an operator tests and what its value names; either is null when it has none.</summary>
    private readonly record struct OperatorKind(FilterField? Field, FilterValueType? Named);

    /// <summary>Typed text with its tokens; those that end before <c>SettledEnd</c> are done being typed.</summary>
    private readonly record struct Tokenized(string Text, IReadOnlyList<SearchToken> Found, int SettledEnd);
}
