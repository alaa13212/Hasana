using System.Globalization;
using Hasana.Application.Filtering;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Search;

/// <summary>
///     The conditions the operators typed in a search stand for in a filter of one kind, tasks or projects: for each operator, the field it tests, what its value names,
///     and the values that need no lookup with the condition each stands for.
/// </summary>
public sealed class TypedConditions
{
    private static readonly WorkStatus[] OPEN_STATUSES_EXCLUDED = [WorkStatus.Done, WorkStatus.Approved, WorkStatus.Rejected];
    private static readonly WorkStatus[] DONE_STATUSES = [WorkStatus.Done, WorkStatus.Approved];

    private static readonly RelativeDay[] PERIODS =
    [
        RelativeDay.Today, RelativeDay.Yesterday, RelativeDay.Tomorrow, RelativeDay.ThisWeek, RelativeDay.LastWeek, RelativeDay.NextWeek, RelativeDay.ThisMonth,
        RelativeDay.LastMonth, RelativeDay.NextMonth,
    ];

    private static readonly OperatorKind FIND = new(null, null, Enum.GetValues<FilterOf>().Select(of => new TypedValue(SearchOperators.Spelled(of), of, null)).ToList());

    /// <summary>The conditions of a filter of tasks.</summary>
    public static TypedConditions Tasks { get; } = new(new Dictionary<SearchOperator, OperatorKind>
    {
        [SearchOperator.Assignee] = Named(FilterField.Assignee, FilterValueType.Person),
        [SearchOperator.Requester] = Named(FilterField.Requester, FilterValueType.Person),
        [SearchOperator.Follower] = Named(FilterField.Follower, FilterValueType.Person),
        [SearchOperator.Reviewer] = Named(FilterField.Reviewer, FilterValueType.Person),
        [SearchOperator.Team] = Named(FilterField.AssigneeTeam, FilterValueType.Team),
        [SearchOperator.Project] = Named(FilterField.Project, FilterValueType.Project),
        [SearchOperator.Section] = Named(FilterField.Section, FilterValueType.Section),
        [SearchOperator.Tag] = Named(FilterField.Tag, FilterValueType.Tag),
        [SearchOperator.Is] = new(null, null,
        [
            new TypedValue(SearchOperators.OPEN, SearchValue.Open, () => Statuses(FilterOperator.IsNot, OPEN_STATUSES_EXCLUDED)),
            new TypedValue(SearchOperators.DONE, SearchValue.Done, () => Statuses(FilterOperator.Is, DONE_STATUSES)),
            new TypedValue(SearchOperators.BLOCKED, FilterField.Blocked, () => new FilterCondition { Field = FilterField.Blocked, Operator = FilterOperator.Is }),
            new TypedValue(SearchOperators.BLOCKING, FilterField.Blocking, () => new FilterCondition { Field = FilterField.Blocking, Operator = FilterOperator.Is }),
            new TypedValue(SearchOperators.MILESTONE, FilterField.Milestone, () => new FilterCondition { Field = FilterField.Milestone, Operator = FilterOperator.Is }),
            new TypedValue(SearchOperators.OUTSIDE, FilterField.Outside, () => new FilterCondition { Field = FilterField.Outside, Operator = FilterOperator.Is }),
            new TypedValue(SearchOperators.LATE, FilterField.Late, () => new FilterCondition { Field = FilterField.Late, Operator = FilterOperator.Is }),
        ]),
        [SearchOperator.Due] = Dated(FilterField.DueDate),
        [SearchOperator.Start] = Dated(FilterField.StartDate),
        [SearchOperator.Related] = Named(FilterField.RelatedTo, FilterValueType.Task),
        [SearchOperator.Form] = Named(FilterField.Form, FilterValueType.Form),
        [SearchOperator.Find] = FIND,
    });

    /// <summary>The conditions of a filter of projects.</summary>
    public static TypedConditions Projects { get; } = new(new Dictionary<SearchOperator, OperatorKind>
    {
        [SearchOperator.Team] = Named(FilterField.ProjectTeam, FilterValueType.Team),
        [SearchOperator.Owner] = Named(FilterField.ProjectOwner, FilterValueType.Person),
        [SearchOperator.Is] = new(null, null,
        [
            new TypedValue(SearchOperators.OPEN, SearchValue.OpenProject, () => new FilterCondition { Field = FilterField.ProjectCompleted, Operator = FilterOperator.Is, IsNo = true }),
            new TypedValue(SearchOperators.DONE, FilterField.ProjectCompleted, () => new FilterCondition { Field = FilterField.ProjectCompleted, Operator = FilterOperator.Is }),
            new TypedValue(SearchOperators.LATE, FilterField.ProjectLate, () => new FilterCondition { Field = FilterField.ProjectLate, Operator = FilterOperator.Is }),
        ]),
        [SearchOperator.Start] = Dated(FilterField.ProjectStartDate),
        [SearchOperator.Finish] = Dated(FilterField.TargetFinish),
        [SearchOperator.Kind] = new(FilterField.ProjectKind, null, Enum.GetValues<ProjectKind>().Select(kind => Choice(FilterField.ProjectKind, kind)).ToList()),
        [SearchOperator.Status] = new(FilterField.ProjectStatus, null,
        [
            .. Enum.GetValues<StatusUpdateValue>().Select(value => Choice(FilterField.ProjectStatus, value)),
            new TypedValue(SearchOperators.NONE, SearchValue.NoStatus, () => None(FilterField.ProjectStatus)),
        ]),
        [SearchOperator.Find] = FIND,
    });

    private readonly Dictionary<SearchOperator, OperatorKind> _kinds;

    private TypedConditions(Dictionary<SearchOperator, OperatorKind> kinds) => _kinds = kinds;

    /// <summary>The conditions of a filter of <paramref name="of" />.</summary>
    public static TypedConditions For(FilterOf of) => of == FilterOf.Projects ? Projects : Tasks;

    /// <summary>
    ///     The value typed after an operator that writes <paramref name="condition" />, such as <c>open</c>, <c>on-track</c>, <c>none</c> or <c>+3d</c>, read in a filter of the kind its
    ///     field is of; null for a condition no operator writes.
    /// </summary>
    public static TypedValue? ValueOf(FilterCondition condition)
    {
        TypedConditions reading = For(FilterFields.Of(condition.Field));
        if (reading._kinds.Values.SelectMany(kind => kind.Values).FirstOrDefault(value => value.Condition is { } make && IsSame(make(), condition)) is { } typed)
            return typed;

        bool isDated = reading._kinds.Values.Any(kind => kind.IsDated && kind.Field == condition.Field);
        return isDated && condition is { Operator: FilterOperator.Is, Date: { } date } && SearchOperators.WrittenTextOf(date) is { } text
            ? new TypedValue(text, date.Kind, () => condition)
            : null;
    }

    /// <summary>Whether <paramref name="searchOperator" /> stands for a condition, or the switch, in a filter of this kind.</summary>
    public bool IsFor(SearchOperator searchOperator) => _kinds.ContainsKey(searchOperator);

    /// <summary>The filter field the operator tests; null for an operator that names more than one, or none.</summary>
    public FilterField? FieldOf(SearchOperator searchOperator) => _kinds.TryGetValue(searchOperator, out OperatorKind? kind) ? kind.Field : null;

    /// <summary>What the value of <paramref name="searchOperator" /> names; null when its values need no lookup or the kind lacks it.</summary>
    public FilterValueType? NamedTypeOf(SearchOperator searchOperator) => _kinds.GetValueOrDefault(searchOperator)?.NamedType;

    /// <summary>
    ///     The values of <paramref name="searchOperator" /> that need no lookup, in the order they are offered: switch kinds, the values of <see cref="SearchOperator.Is" />,
    ///     periods, project kinds, Status update values, <see cref="FilterValues.ME" /> for people and teams, and <see cref="SearchOperators.NONE" /> for
    ///     what a task or project may have none of; empty for an operator the kind lacks.
    /// </summary>
    public IReadOnlyList<TypedValue> ValuesOf(SearchOperator searchOperator) => _kinds.GetValueOrDefault(searchOperator)?.Values ?? [];

    /// <summary>
    ///     The condition a value that needs no lookup stands for; null for a value that is not one of <see cref="ValuesOf" />, a written date, a day count or a span of days, for an
    ///     operator the kind lacks, and for <see cref="SearchOperator.Find" />.
    /// </summary>
    public FilterCondition? ConditionOf(SearchOperator searchOperator, string value)
    {
        if (!_kinds.TryGetValue(searchOperator, out OperatorKind? kind))
            return null;

        string text = value.ToLowerInvariant();
        if (kind.Values.FirstOrDefault(typed => typed.Text == text) is { } found)
            return found.Condition?.Invoke();

        return kind is { IsDated: true, Field: { } field } && SearchOperators.WrittenDateOf(text) is { } date
            ? new FilterCondition { Field = field, Operator = FilterOperator.Is, Date = date }
            : null;
    }

    /// <summary>The condition for the person, team, project, section, tag, task or Form with <paramref name="id" />, for an operator whose value names one that the kind has.</summary>
    public FilterCondition ConditionOf(SearchOperator searchOperator, long id) =>
        FieldOf(searchOperator) is { } field && NamedTypeOf(searchOperator) is not null
            ? Is(field, id.ToString(CultureInfo.InvariantCulture))
            : throw new ArgumentOutOfRangeException(nameof(searchOperator), searchOperator, null);

    /// <summary>
    ///     Splits <paramref name="text" /> into its words, the kind a typed <see cref="SearchOperator.Find" /> switches to, and the conditions of every operator whose value
    ///     needs no lookup, read for that kind or else this one; any other stays in the words.
    /// </summary>
    public SearchTyped Extract(string text, IReadOnlyDictionary<string, SearchOperator> names) => Split(new Tokenized(text, SearchOperators.Tokens(text, names), text.Length + 1));

    /// <summary>Like <see cref="Extract" />, but the token the text ends with stays in the words.</summary>
    public SearchTyped ExtractSettled(string text, IReadOnlyDictionary<string, SearchOperator> names) => Split(new Tokenized(text, SearchOperators.Tokens(text, names), text.Length));

    /// <summary>The words for having none of a field of <paramref name="type" />.</summary>
    public static SearchValue NoneOf(FilterValueType type) => type switch
    {
        FilterValueType.Person => SearchValue.Nobody,
        FilterValueType.Team => SearchValue.NoTeam,
        FilterValueType.Project => SearchValue.NoProject,
        FilterValueType.Section => SearchValue.NoSection,
        FilterValueType.Tag => SearchValue.NoTag,
        FilterValueType.Task => SearchValue.NoTask,
        FilterValueType.Form => SearchValue.NoForm,
        FilterValueType.StatusUpdateValue => SearchValue.NoStatus,
        _ => SearchValue.NoValue,
    };

    private static OperatorKind Named(FilterField field, FilterValueType type)
    {
        TypedValue[] mine = type switch
        {
            FilterValueType.Person => [new TypedValue(FilterValues.ME, SearchValue.Me, () => Is(field, FilterValues.ME))],
            FilterValueType.Team => [new TypedValue(FilterValues.ME, SearchValue.MyTeams, () => Is(field, FilterValues.ME))],
            _ => [],
        };
        bool canHaveNone = FilterFields.KindOf(None(field)) == FilterFieldKind.Choice;
        return new OperatorKind(field, type, canHaveNone ? [.. mine, new TypedValue(SearchOperators.NONE, NoneOf(type), () => None(field))] : mine);
    }

    private static FilterCondition None(FilterField field) => new() { Field = field, Operator = FilterOperator.Is, HasNone = true };

    private static OperatorKind Dated(FilterField field) =>
        new(field, null, PERIODS.Select(period => new TypedValue(SearchOperators.Spelled(period), period, () => new FilterCondition { Field = field, Operator = FilterOperator.Is, Date = new FilterDate { Kind = period } })).ToList())
        {
            IsDated = true,
        };

    private static TypedValue Choice<T>(FilterField field, T value) where T : struct, Enum => new(SearchOperators.Spelled(value), value, () => Is(field, value.ToString()));

    private static FilterCondition Statuses(FilterOperator comparison, WorkStatus[] statuses) =>
        new() { Field = FilterField.Status, Operator = comparison, Values = statuses.Select(status => status.ToString()).ToList() };

    private static FilterCondition Is(FilterField field, string value) => new() { Field = field, Operator = FilterOperator.Is, Values = [value] };

    private static bool IsSame(FilterCondition first, FilterCondition second) =>
        first.Field == second.Field && first.Operator == second.Operator && first.IsNo == second.IsNo && first.HasNone == second.HasNone && first.Values.SequenceEqual(second.Values) &&
        IsSame(first.Date, second.Date);

    private static bool IsSame(FilterDate? first, FilterDate? second) =>
        first is null || second is null ? first == second : first.IsSameAs(second);

    private SearchTyped Split(Tokenized typed)
    {
        (string text, IReadOnlyList<SearchToken> found, int settledEnd) = typed;
        List<SearchToken> settled = found.Where(token => token.End < settledEnd).ToList();
        List<SearchToken> taken = new();
        FilterOf? switched = null;
        foreach (SearchToken token in settled.Where(token => token.Operator == SearchOperator.Find))
        {
            if (FIND.Values.FirstOrDefault(value => value.Text == token.Value.ToLowerInvariant()) is not { Words: FilterOf kind })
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

    /// <summary>The filter field an operator tests, what its value names, and its values that need no lookup; a dated one also takes written dates, day counts and spans of days.</summary>
    private sealed record OperatorKind(FilterField? Field, FilterValueType? NamedType, IReadOnlyList<TypedValue> Values)
    {
        public bool IsDated { get; init; }
    }

    /// <summary>Typed text with its tokens; those that end before <c>SettledEnd</c> are done being typed.</summary>
    private readonly record struct Tokenized(string Text, IReadOnlyList<SearchToken> Found, int SettledEnd);
}
