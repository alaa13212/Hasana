using Hasana.Application.Filtering;

namespace Hasana.Application.Projects;

/// <summary>What a Delivery project's Overview shows of its Milestones: its progress, and the latest reached one followed by the next open ones by date.</summary>
public sealed record ProjectMilestones(MilestoneProgress Progress, IReadOnlyList<MilestoneView> Listed)
{
    /// <summary>The most Milestones the Overview lists.</summary>
    public const int MAX_LISTED = 5;

    /// <summary>The filter that lists a project's Milestones.</summary>
    public static FilterGroup Filter() => new() { Conditions = [new FilterCondition { Field = FilterField.Milestone, Operator = FilterOperator.Is }] };
}
