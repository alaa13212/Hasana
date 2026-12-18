using System.Globalization;
using Hasana.Application.Refusals;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Filtering;

// ReSharper disable ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract -- a filter read from an address or a request holds null where its types say none.

/// <summary>What makes a filter one that can be run: its size, its comparisons and its values.</summary>
public static class FilterRules
{
    /// <summary>The most conditions and groups a filter holds.</summary>
    public const int MAX_PARTS = 50;

    /// <summary>How deep groups nest, the outermost counted.</summary>
    public const int MAX_DEPTH = 3;

    /// <summary>The most values one condition compares with.</summary>
    public const int MAX_VALUES = 100;

    /// <summary>The longest value a condition compares with.</summary>
    public const int MAX_VALUE_LENGTH = 200;

    /// <summary>Refuses with <see cref="Refusal.InvalidFilter" /> a filter <see cref="IsValid" /> turns down.</summary>
    public static void Enforce(FilterGroup? filter)
    {
        if (filter is not null && !IsValid(filter))
            throw new RefusedException(Refusal.InvalidFilter);
    }

    /// <summary>Whether <paramref name="filter" /> is within the limits and every condition compares what its field takes.</summary>
    public static bool IsValid(FilterGroup filter)
    {
        int parts = 0;
        return Check(filter, 1);

        bool Check(FilterGroup group, int depth)
        {
            if (depth > MAX_DEPTH || group.Conditions is null || group.Groups is null)
                return false;

            parts += group.Conditions.Count + group.Groups.Count;
            return parts <= MAX_PARTS
                   && group.Conditions.All(IsValidCondition)
                   && group.Groups.All(inner => inner is not null && Check(inner, depth + 1));
        }
    }

    private static bool IsValidCondition(FilterCondition? condition)
    {
        if (condition?.Values is not { } values || !Enum.IsDefined(condition.Field) || !FilterFields.OperatorsOf(condition).Contains(condition.Operator))
            return false;

        if (values.Count > MAX_VALUES || condition.CustomName?.Length > MAX_VALUE_LENGTH || values.Any(value => value is null || value.Length > MAX_VALUE_LENGTH))
            return false;

        if (condition.Date is { } date && !Enum.IsDefined(date.Kind))
            return false;

        return condition.Field switch
        {
            FilterField.Status => values.All(IsName<WorkStatus>),
            FilterField.ReviewState => values.All(IsName<ReviewState>),
            FilterField.DueVersusRequested => values.All(IsName<DueVersusRequested>),
            FilterField.Late or FilterField.StaleApprovals => values.All(value => value is FilterValues.YES or FilterValues.NO),
            FilterField.Assignee or FilterField.AssigneeTeam or FilterField.Requester or FilterField.Follower or FilterField.WhoMustAct
                or FilterField.Reviewer or FilterField.Intake => values.All(value => value == FilterValues.ME || IsId(value)),
            FilterField.Project or FilterField.Section or FilterField.Tag => values.All(IsId),
            _ => true,
        };
    }

    private static bool IsName<T>(string value) where T : struct, Enum => Enum.TryParse(value, out T parsed) && Enum.IsDefined(parsed);

    private static bool IsId(string value) => long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _);
}
