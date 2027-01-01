using Hasana.Application.Filtering;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Projects;

/// <summary>How many of a project's open tasks the caller may read wait in a team's Intake, are in review, await a decision, are late, or are assigned to the caller.</summary>
public sealed record OverviewCounts(int WaitingInIntake, int InReview, int AwaitingDecision, int Late, int Mine = 0)
{
    /// <summary>The statuses that count as in review: every review status of an open task other than Awaiting decision.</summary>
    public static IReadOnlyList<WorkStatus> ReviewStatuses { get; } = [WorkStatus.InReview, WorkStatus.ChangesRequested, WorkStatus.ReviewRejected];

    /// <summary>The filter that lists the tasks counted as the reader's own.</summary>
    public static FilterGroup MineFilter() => ReadyFilters.MyOpen();

    /// <summary>The filter that lists the tasks counted as waiting in Intake.</summary>
    public static FilterGroup IntakeFilter() => new() { Conditions = [new FilterCondition { Field = FilterField.Intake, Operator = FilterOperator.IsNot, HasNone = true }] };

    /// <summary>The filter that lists the tasks counted as in review.</summary>
    public static FilterGroup ReviewFilter() => StatusFilter(ReviewStatuses);

    /// <summary>The filter that lists the tasks counted as awaiting a decision.</summary>
    public static FilterGroup DecisionFilter() => StatusFilter([WorkStatus.AwaitingDecision]);

    /// <summary>The filter that lists the tasks counted as late.</summary>
    public static FilterGroup LateFilter() => ReadyFilters.Of(ReadyFilter.Late);

    /// <summary>The counts, each how many tasks <paramref name="countAsync" /> finds its filter lists.</summary>
    public static async Task<OverviewCounts> FromAsync(Func<FilterGroup, Task<int>> countAsync) =>
        new(await countAsync(IntakeFilter()), await countAsync(ReviewFilter()), await countAsync(DecisionFilter()), await countAsync(LateFilter()), await countAsync(MineFilter()));

    private static FilterGroup StatusFilter(IReadOnlyList<WorkStatus> statuses) => new()
    {
        Conditions = [new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.Is, Values = statuses.Select(status => status.ToString()).ToList() }],
    };
}
