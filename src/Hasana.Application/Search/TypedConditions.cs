using System.Globalization;
using Hasana.Application.Filtering;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Search;

/// <summary>The conditions the operators typed in a search stand for in a filter of one kind, tasks or projects.</summary>
public sealed class TypedConditions
{
    private static readonly WorkStatus[] OPEN_STATUSES_EXCLUDED = [WorkStatus.Done, WorkStatus.Approved, WorkStatus.Rejected];
    private static readonly WorkStatus[] DONE_STATUSES = [WorkStatus.Done, WorkStatus.Approved];

    /// <summary>The conditions of a filter of tasks.</summary>
    public static TypedConditions Tasks { get; } = new(new Dictionary<SearchOperator, OperatorKind>
    {
        [SearchOperator.Assignee] = new(FilterField.Assignee, FilterValueType.Person),
        [SearchOperator.Requester] = new(FilterField.Requester, FilterValueType.Person),
        [SearchOperator.Follower] = new(FilterField.Follower, FilterValueType.Person),
        [SearchOperator.Reviewer] = new(FilterField.Reviewer, FilterValueType.Person),
        [SearchOperator.Team] = new(FilterField.AssigneeTeam, FilterValueType.Team),
        [SearchOperator.Project] = new(FilterField.Project, FilterValueType.Project),
        [SearchOperator.Section] = new(FilterField.Section, FilterValueType.Section),
        [SearchOperator.Tag] = new(FilterField.Tag, FilterValueType.Tag),
        [SearchOperator.Is] = new(null, null),
        [SearchOperator.Due] = new(FilterField.DueDate, null),
        [SearchOperator.Start] = new(FilterField.StartDate, null),
        [SearchOperator.Related] = new(FilterField.RelatedTo, FilterValueType.Task),
        [SearchOperator.Find] = new(null, null),
    }, new Dictionary<string, Func<FilterCondition>>
    {
        [SearchOperators.OPEN] = () => new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.IsNot, Values = OPEN_STATUSES_EXCLUDED.Select(status => status.ToString()).ToList() },
        [SearchOperators.DONE] = () => new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.Is, Values = DONE_STATUSES.Select(status => status.ToString()).ToList() },
        [SearchOperators.BLOCKED] = () => new FilterCondition { Field = FilterField.Blocked, Operator = FilterOperator.Is },
        [SearchOperators.BLOCKING] = () => new FilterCondition { Field = FilterField.Blocking, Operator = FilterOperator.Is },
    });

    /// <summary>The conditions of a filter of projects.</summary>
    public static TypedConditions Projects { get; } = new(new Dictionary<SearchOperator, OperatorKind>
    {
        [SearchOperator.Team] = new(FilterField.ProjectTeam, FilterValueType.Team),
        [SearchOperator.Owner] = new(FilterField.ProjectOwner, FilterValueType.Person),
        [SearchOperator.Is] = new(null, null),
        [SearchOperator.Start] = new(FilterField.ProjectStartDate, null),
        [SearchOperator.Finish] = new(FilterField.TargetFinish, null),
        [SearchOperator.Kind] = new(FilterField.ProjectKind, null),
        [SearchOperator.Status] = new(FilterField.ProjectStatus, null),
        [SearchOperator.Find] = new(null, null),
    }, new Dictionary<string, Func<FilterCondition>>
    {
        [SearchOperators.OPEN] = () => new FilterCondition { Field = FilterField.ProjectCompleted, Operator = FilterOperator.Is, IsNo = true },
        [SearchOperators.DONE] = () => new FilterCondition { Field = FilterField.ProjectCompleted, Operator = FilterOperator.Is },
        [SearchOperators.LATE] = () => new FilterCondition { Field = FilterField.ProjectLate, Operator = FilterOperator.Is },
    });

    private readonly Dictionary<SearchOperator, OperatorKind> _kinds;
    private readonly Dictionary<string, Func<FilterCondition>> _isConditions;

    private TypedConditions(Dictionary<SearchOperator, OperatorKind> kinds, Dictionary<string, Func<FilterCondition>> isConditions)
    {
        _kinds = kinds;
        _isConditions = isConditions;
    }

    /// <summary>The conditions of a filter of <paramref name="of" />.</summary>
    public static TypedConditions For(FilterOf of) => of == FilterOf.Projects ? Projects : Tasks;

    /// <summary>Whether <paramref name="searchOperator" /> stands for a condition, or the switch, in a filter of this kind.</summary>
    public bool IsFor(SearchOperator searchOperator) => _kinds.ContainsKey(searchOperator);

    /// <summary>The filter field the operator tests; null for an operator that names more than one, or none.</summary>
    public FilterField? FieldOf(SearchOperator searchOperator) => _kinds.TryGetValue(searchOperator, out OperatorKind kind) ? kind.Field : null;

    /// <summary>What the value of <paramref name="searchOperator" /> names; null when its values need no lookup or the kind lacks it.</summary>
    public FilterValueType? NamedTypeOf(SearchOperator searchOperator) => _kinds.GetValueOrDefault(searchOperator).Named;

    /// <summary>
    ///     The values of <paramref name="searchOperator" /> that need no lookup: switch kinds, project kinds, Status update values, days, the values of
    ///     <see cref="SearchOperator.Is" />, and <see cref="FilterValues.ME" /> for people and teams; none for an operator the kind lacks.
    /// </summary>
    public IReadOnlyList<string> StaticValuesOf(SearchOperator searchOperator)
    {
        if (!IsFor(searchOperator))
            return [];

        return searchOperator switch
        {
            SearchOperator.Is => _isConditions.Keys.ToList(),
            SearchOperator.Find or SearchOperator.Due or SearchOperator.Start or SearchOperator.Finish or SearchOperator.Kind or SearchOperator.Status => SearchOperators.ValuesOf(searchOperator),
            _ when NamedTypeOf(searchOperator) is FilterValueType.Person or FilterValueType.Team => [FilterValues.ME],
            _ => [],
        };
    }

    /// <summary>
    ///     The condition a value that needs no lookup stands for; null for a value that is not one of <see cref="StaticValuesOf" />, a date or a day count, for an operator
    ///     the kind lacks, and for <see cref="SearchOperator.Find" />.
    /// </summary>
    public FilterCondition? ConditionOf(SearchOperator searchOperator, string value)
    {
        if (!IsFor(searchOperator))
            return null;

        string text = value.ToLowerInvariant();
        return searchOperator switch
        {
            SearchOperator.Is => _isConditions.TryGetValue(text, out Func<FilterCondition>? make) ? make() : null,
            SearchOperator.Find => null,
            _ when FieldOf(searchOperator) is { } field && NamedTypeOf(searchOperator) is null => SearchOperators.ConditionOf(field, text),
            _ => text == FilterValues.ME && NamedTypeOf(searchOperator) is FilterValueType.Person or FilterValueType.Team ? Named(FieldOf(searchOperator)!.Value, FilterValues.ME) : null,
        };
    }

    /// <summary>The condition for the person, team, project, section, tag or task with <paramref name="id" />, for an operator whose value names one that the kind has.</summary>
    public FilterCondition ConditionOf(SearchOperator searchOperator, long id) =>
        FieldOf(searchOperator) is { } field && NamedTypeOf(searchOperator) is not null
            ? Named(field, id.ToString(CultureInfo.InvariantCulture))
            : throw new ArgumentOutOfRangeException(nameof(searchOperator), searchOperator, null);

    /// <summary>
    ///     Splits <paramref name="text" /> into its words, the kind a typed <see cref="SearchOperator.Find" /> switches to, and the conditions of every operator whose value
    ///     needs no lookup, read for that kind or else this one; any other stays in the words.
    /// </summary>
    public SearchTyped Extract(string text, IReadOnlyDictionary<string, SearchOperator> names) => Split(new Tokenized(text, SearchOperators.Tokens(text, names), text.Length + 1));

    /// <summary>Like <see cref="Extract" />, but the token the text ends with stays in the words.</summary>
    public SearchTyped ExtractSettled(string text, IReadOnlyDictionary<string, SearchOperator> names) => Split(new Tokenized(text, SearchOperators.Tokens(text, names), text.Length));

    /// <summary>The value of <see cref="SearchOperator.Is" /> that writes <paramref name="condition" />; null for none.</summary>
    internal string? IsValueOf(FilterCondition condition) => _isConditions.FirstOrDefault(pair => IsSame(pair.Value(), condition)).Key;

    private static bool IsSame(FilterCondition first, FilterCondition second) => first.Field == second.Field && first.Operator == second.Operator && first.IsNo == second.IsNo && first.Values.SequenceEqual(second.Values);

    private static FilterCondition Named(FilterField field, string value) => new() { Field = field, Operator = FilterOperator.Is, Values = [value] };

    private SearchTyped Split(Tokenized typed)
    {
        (string text, IReadOnlyList<SearchToken> found, int settledEnd) = typed;
        List<SearchToken> settled = found.Where(token => token.End < settledEnd).ToList();
        List<SearchToken> taken = new();
        FilterOf? switched = null;
        foreach (SearchToken token in settled.Where(token => token.Operator == SearchOperator.Find))
        {
            if (SearchOperators.FindOf(token.Value) is not { } kind)
                continue;

            switched = kind;
            taken.Add(token);
        }

        TypedConditions reading = switched is { } picked ? For(picked) : this;
        List<FilterCondition> conditions = new();
        foreach (SearchToken token in settled)
        {
            if (reading.ConditionOf(token.Operator, token.Value) is not { } condition)
                continue;

            conditions.Add(condition);
            taken.Add(token);
        }

        string words = taken.OrderByDescending(token => token.Start).Aggregate(text, (rest, token) => rest.Remove(token.Start, token.Length));
        return new SearchTyped(SearchOperators.Squeezed(words), conditions, switched);
    }

    /// <summary>The filter field an operator tests and what its value names; either is null when it has none.</summary>
    private readonly record struct OperatorKind(FilterField? Field, FilterValueType? Named);

    /// <summary>Typed text with its tokens; those that end before <c>SettledEnd</c> are done being typed.</summary>
    private readonly record struct Tokenized(string Text, IReadOnlyList<SearchToken> Found, int SettledEnd);
}
