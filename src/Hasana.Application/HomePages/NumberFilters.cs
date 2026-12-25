using System.Globalization;
using Hasana.Application.Filtering;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Application.HomePages;

/// <summary>The filter nearest to what each number of the Home page counts, by which Search lists it.</summary>
public static class NumberFilters
{
    /// <summary>How many days back a completed task counts, today among them.</summary>
    public const int COMPLETED_DAYS = 30;

    private static readonly FilterCondition OPEN = new() { Field = FilterField.CompletedOn, Operator = FilterOperator.IsEmpty };

    private static readonly FilterCondition LATE = new() { Field = FilterField.Late, Operator = FilterOperator.Is };

    private static readonly FilterCondition COMPLETED = new()
    {
        Field = FilterField.CompletedOn,
        Operator = FilterOperator.OnOrAfter,
        Date = new FilterDate { Kind = RelativeDay.DaysAgo, Count = COMPLETED_DAYS - 1 },
    };

    /// <summary>The late tasks assigned to the reader.</summary>
    public static FilterGroup MyLate() => All(Is(FilterField.Assignee, FilterValues.ME), LATE);

    /// <summary>The tasks assigned to the reader and completed lately.</summary>
    public static FilterGroup MyCompleted() => All(Is(FilterField.Assignee, FilterValues.ME), COMPLETED);

    /// <summary>The tasks of others that wait on the reader.</summary>
    public static FilterGroup OwedByMe() => All(Is(FilterField.WhoMustAct, FilterValues.ME), Is(FilterField.Assignee, FilterValues.ME).With(FilterOperator.IsNot));

    /// <summary>The open tasks of a team.</summary>
    public static FilterGroup OpenOf(long teamId) => All(Is(FilterField.AssigneeTeam, IdOf(teamId)), OPEN);

    /// <summary>The late tasks of a team.</summary>
    public static FilterGroup LateOf(long teamId) => All(Is(FilterField.AssigneeTeam, IdOf(teamId)), LATE);

    /// <summary>The tasks of a team completed lately.</summary>
    public static FilterGroup CompletedOf(long teamId) => All(Is(FilterField.AssigneeTeam, IdOf(teamId)), COMPLETED);

    /// <summary>The tasks that wait in a team's Intake.</summary>
    public static FilterGroup InIntakeOf(long teamId) => All(Is(FilterField.Intake, IdOf(teamId)));

    /// <summary>The tasks of a team in review or awaiting a decision.</summary>
    public static FilterGroup UnderReviewOf(long teamId) =>
        All(Is(FilterField.AssigneeTeam, IdOf(teamId)), Is(FilterField.Status, nameof(WorkStatus.InReview), nameof(WorkStatus.AwaitingDecision)));

    /// <summary>A team's Delivery projects not completed and not starting later.</summary>
    public static FilterGroup ActiveProjectsOf(long teamId)
    {
        FilterGroup filter = All(
            Is(FilterField.ProjectTeam, IdOf(teamId)),
            Is(FilterField.ProjectKind, nameof(ProjectKind.Delivery)),
            new FilterCondition { Field = FilterField.ProjectCompleted, Operator = FilterOperator.Is, IsNo = true });
        filter.Of = FilterOf.Projects;
        filter.Groups =
        [
            new FilterGroup
            {
                Of = FilterOf.Projects,
                IsAny = true,
                Conditions =
                [
                    new FilterCondition { Field = FilterField.ProjectStartDate, Operator = FilterOperator.IsEmpty },
                    new FilterCondition { Field = FilterField.ProjectStartDate, Operator = FilterOperator.OnOrBefore, Date = new FilterDate { Kind = RelativeDay.Today } },
                ],
            },
        ];
        return filter;
    }

    private static string IdOf(long teamId) => teamId.ToString(CultureInfo.InvariantCulture);

    private static FilterCondition Is(FilterField field, params string[] values) => new() { Field = field, Operator = FilterOperator.Is, Values = [.. values] };

    private static FilterGroup All(params FilterCondition[] conditions) => new() { Conditions = [.. conditions] };
}
