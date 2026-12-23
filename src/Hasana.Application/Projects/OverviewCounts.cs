using Hasana.Application.Filtering;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Projects;

/// <summary>How many of a project's open tasks the caller may read wait in a team's Intake, are in review, await a decision, or are late.</summary>
public sealed record OverviewCounts(int WaitingInIntake, int InReview, int AwaitingDecision, int Late)
{
    /// <summary>The statuses that count as in review: every review status of an open task other than Awaiting decision.</summary>
    private static IReadOnlyList<WorkStatus> ReviewStatuses { get; } = [WorkStatus.InReview, WorkStatus.ChangesRequested, WorkStatus.ReviewRejected];

    /// <summary>The filter that lists the tasks counted as waiting in Intake.</summary>
    public static FilterGroup IntakeFilter() => new() { Conditions = [new FilterCondition { Field = FilterField.Intake, Operator = FilterOperator.IsNotEmpty }] };

    /// <summary>The filter that lists the tasks counted as in review.</summary>
    public static FilterGroup ReviewFilter() => StatusFilter(ReviewStatuses);

    /// <summary>The filter that lists the tasks counted as awaiting a decision.</summary>
    public static FilterGroup DecisionFilter() => StatusFilter([WorkStatus.AwaitingDecision]);

    /// <summary>The filter that lists the tasks counted as late.</summary>
    public static FilterGroup LateFilter() => ReadyFilters.Of(ReadyFilter.Late);

    private static FilterGroup StatusFilter(IReadOnlyList<WorkStatus> statuses) => new()
    {
        Conditions = [new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.Is, Values = statuses.Select(status => status.ToString()).ToList() }],
    };
}
