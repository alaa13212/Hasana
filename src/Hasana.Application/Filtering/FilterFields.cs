using Hasana.Domain.Tasks;

namespace Hasana.Application.Filtering;

/// <summary>What each field of a filter takes and how it may be compared.</summary>
public static class FilterFields
{
    private static readonly FilterFieldShape TEXT = new(FilterFieldKind.Text, FilterValueType.Words);
    private static readonly FilterFieldShape NUMBER = new(FilterFieldKind.Number, FilterValueType.Number);
    private static readonly FilterFieldShape DURATION = new(FilterFieldKind.Number, FilterValueType.Duration);
    private static readonly FilterFieldShape DATE = new(FilterFieldKind.Date, FilterValueType.Date);
    private static readonly FilterFieldShape FLAG = new(FilterFieldKind.Flag, FilterValueType.Flag);
    private static readonly FilterFieldShape PERSON = new(FilterFieldKind.Choice, FilterValueType.Person);
    private static readonly FilterFieldShape TEAM = new(FilterFieldKind.Choice, FilterValueType.Team);

    private static readonly HashSet<FilterField> PROJECT_FIELDS =
    [
        FilterField.ProjectKind, FilterField.ProjectTeam, FilterField.ProjectStartDate, FilterField.TargetFinish, FilterField.ProjectLate, FilterField.ProjectCompleted,
        FilterField.ProjectStatus, FilterField.ProjectOwner,
    ];

    /// <summary>The kinds of thing whose ids a filter or a number of a Report holds and whose names can be looked up.</summary>
    public static IReadOnlyList<FilterValueType> NamedTypes { get; } = [FilterValueType.Person, FilterValueType.Team, FilterValueType.Project, FilterValueType.Portfolio, FilterValueType.Section, FilterValueType.Tag, FilterValueType.Task, FilterValueType.Form];

    /// <summary>The built-in fields a filter of <paramref name="of" /> offers, Custom fields left out.</summary>
    public static IReadOnlyList<FilterField> FieldsOf(FilterOf of) =>
        Enum.GetValues<FilterField>().Where(field => field != FilterField.CustomField && Of(field) == of).ToList();

    /// <summary>A new condition of a filter of <paramref name="of" />: its first field, compared the default way, with no value yet.</summary>
    public static FilterCondition FirstOf(FilterOf of)
    {
        FilterCondition condition = new() { Field = FieldsOf(of)[0] };
        condition.Operator = OperatorsOf(condition)[0];
        return condition;
    }

    /// <summary>What a filter whose condition tests <paramref name="field" /> narrows.</summary>
    public static FilterOf Of(FilterField field) => PROJECT_FIELDS.Contains(field) ? FilterOf.Projects : FilterOf.Tasks;

    /// <summary>What the field of <paramref name="condition" /> takes.</summary>
    public static FilterFieldShape ShapeOf(FilterCondition condition) => condition.Field switch
    {
        FilterField.Name or FilterField.Description => TEXT,
        FilterField.RoundCount or FilterField.ReviewWaitDays or FilterField.PushCount or FilterField.ShiftPushCount => NUMBER,
        FilterField.DueDate or FilterField.StartDate or FilterField.OriginalDueDate or FilterField.RequestedDate or FilterField.CreatedOn or FilterField.CompletedOn => DATE,
        FilterField.ProjectStartDate or FilterField.TargetFinish => DATE,
        FilterField.Late or FilterField.StaleApprovals or FilterField.Repeats or FilterField.Blocked or FilterField.Blocking or FilterField.Milestone or FilterField.Outside => FLAG,
        FilterField.ProjectLate or FilterField.ProjectCompleted => FLAG,
        FilterField.ProjectKind => new(FilterFieldKind.Fixed, FilterValueType.ProjectKind),
        FilterField.ProjectTeam => new(FilterFieldKind.Fixed, FilterValueType.Team),
        FilterField.ProjectStatus => new(FilterFieldKind.Choice, FilterValueType.StatusUpdateValue),
        FilterField.ProjectOwner => PERSON,
        FilterField.Status => new(FilterFieldKind.Fixed, FilterValueType.Status),
        FilterField.ReviewState => new(FilterFieldKind.Fixed, FilterValueType.ReviewState),
        FilterField.DueVersusRequested => new(FilterFieldKind.Fixed, FilterValueType.DueVersusRequested),
        FilterField.ExpectedDeliverables => new(FilterFieldKind.Fixed, FilterValueType.ExpectedOutcome),
        FilterField.WhoMustAct => new(FilterFieldKind.Fixed, FilterValueType.Person),
        FilterField.Assignee or FilterField.Requester or FilterField.Follower or FilterField.Reviewer => PERSON,
        FilterField.AssigneeTeam or FilterField.Intake => TEAM,
        FilterField.Project => new(FilterFieldKind.Choice, FilterValueType.Project),
        FilterField.Section => new(FilterFieldKind.Choice, FilterValueType.Section),
        FilterField.Tag => new(FilterFieldKind.Choice, FilterValueType.Tag),
        FilterField.RelatedTo => new(FilterFieldKind.Choice, FilterValueType.Task),
        FilterField.Form => new(FilterFieldKind.Choice, FilterValueType.Form),
        _ => condition.CustomKind switch
        {
            CustomFieldKind.Number => NUMBER,
            CustomFieldKind.Date => DATE,
            CustomFieldKind.Duration => DURATION,
            CustomFieldKind.Dropdown => new(FilterFieldKind.Choice, FilterValueType.Option),
            _ => TEXT,
        },
    };

    /// <summary>The kind of answer <paramref name="condition" /> compares with.</summary>
    public static FilterFieldKind KindOf(FilterCondition condition) => ShapeOf(condition).Kind;

    /// <summary>The comparisons offered for <paramref name="condition" />, the default first.</summary>
    public static IReadOnlyList<FilterOperator> OperatorsOf(FilterCondition condition) => KindOf(condition) switch
    {
        FilterFieldKind.Text => [FilterOperator.Contains, FilterOperator.DoesNotContain, FilterOperator.IsEmpty, FilterOperator.IsNotEmpty],
        FilterFieldKind.Number => [FilterOperator.Is, FilterOperator.IsNot, FilterOperator.AtLeast, FilterOperator.AtMost, .. EmptinessOf(condition.Field == FilterField.CustomField)],
        FilterFieldKind.Date => [FilterOperator.Is, FilterOperator.Before, FilterOperator.After, FilterOperator.OnOrBefore, FilterOperator.OnOrAfter, FilterOperator.IsEmpty, FilterOperator.IsNotEmpty],
        FilterFieldKind.Choice => [FilterOperator.Is, FilterOperator.IsNot, FilterOperator.IsEmpty, FilterOperator.IsNotEmpty],
        FilterFieldKind.Fixed => [FilterOperator.Is, FilterOperator.IsNot],
        _ => [FilterOperator.Is],
    };

    /// <summary>Whether <paramref name="filterOperator" /> compares with nothing.</summary>
    public static bool IsUnary(FilterOperator filterOperator) => filterOperator is FilterOperator.IsEmpty or FilterOperator.IsNotEmpty;

    private static IEnumerable<FilterOperator> EmptinessOf(bool canBeEmpty) => canBeEmpty ? [FilterOperator.IsEmpty, FilterOperator.IsNotEmpty] : [];
}
