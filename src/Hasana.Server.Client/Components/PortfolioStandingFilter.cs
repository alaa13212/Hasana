using Hasana.Application.Filtering;
using Hasana.Application.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Components;

/// <summary>The ways a portfolio counts its projects as conditions of the filter of its page.</summary>
public static class PortfolioStandingFilter
{
    /// <summary>The keys of the statuses that <paramref name="standing" /> counts, as a condition on the status picks them; none for <see cref="PortfolioStanding.Late" />.</summary>
    public static IReadOnlyList<string> KeysOf(PortfolioStanding standing) => standing switch
    {
        PortfolioStanding.OnTrack => [nameof(StatusUpdateValue.OnTrack)],
        PortfolioStanding.AtRisk => [nameof(StatusUpdateValue.AtRisk)],
        PortfolioStanding.OffTrack => [nameof(StatusUpdateValue.OffTrack)],
        PortfolioStanding.OnHold => [nameof(StatusUpdateValue.OnHold)],
        PortfolioStanding.Ended => [nameof(StatusUpdateValue.Complete), nameof(StatusUpdateValue.Dropped)],
        PortfolioStanding.Unsaid => [FilterPickExtensions.NONE_KEY],
        _ => [],
    };

    /// <summary>Whether <paramref name="filter" /> asks for what <paramref name="standing" /> counts; null when it asks for a part of it.</summary>
    public static bool? IsIn(PortfolioStanding standing, FilterGroup? filter)
    {
        if (ConditionFor(standing, filter) is not { } condition)
            return false;

        if (standing == PortfolioStanding.Late)
            return !condition.IsNo;

        IReadOnlyList<string> picked = condition.PickedKeys();
        int count = KeysOf(standing).Count(picked.Contains);
        return count == 0 ? false : count == KeysOf(standing).Count ? true : null;
    }

    /// <summary><paramref name="filter" /> asking for what <paramref name="standing" /> counts too, or no more when it does.</summary>
    public static FilterGroup Turned(PortfolioStanding standing, FilterGroup? filter)
    {
        FilterGroup turned = filter?.Copy() ?? new FilterGroup { Of = FilterOf.Projects };
        bool isOn = IsIn(standing, turned) == true;
        if (ConditionFor(standing, turned) is not { } condition)
        {
            condition = standing == PortfolioStanding.Late ? QuickFilter.LateProjects() : new FilterCondition { Field = FilterField.ProjectStatus, Operator = FilterOperator.Is };
            condition.Pick(KeysOf(standing));
            return turned.Joined(condition);
        }

        if (standing == PortfolioStanding.Late)
        {
            condition.IsNo = false;
            return isOn ? turned.Without(turned.Conditions.IndexOf(condition)) : turned;
        }

        List<string> others = condition.PickedKeys().Except(KeysOf(standing)).ToList();
        condition.Pick(isOn ? others : [.. others, .. KeysOf(standing)]);
        return condition.IsUnanswered ? turned.Without(turned.Conditions.IndexOf(condition)) : turned;
    }

    /// <summary>The outermost condition of <paramref name="filter" /> that asks for projects counted by <paramref name="standing" /> or its like; null for none.</summary>
    private static FilterCondition? ConditionFor(PortfolioStanding standing, FilterGroup? filter) =>
        filter?.Conditions.Find(condition => condition.Operator == FilterOperator.Is && condition.Field == (standing == PortfolioStanding.Late ? FilterField.ProjectLate : FilterField.ProjectStatus));
}
