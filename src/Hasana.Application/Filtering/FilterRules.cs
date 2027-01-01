using System.Globalization;
using Hasana.Application.Refusals;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Filtering;

// ReSharper disable ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract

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

    /// <summary>Refuses with <see cref="Refusal.InvalidFilter" /> a filter <see cref="IsValid" />, told <paramref name="canNameRoles" />, turns down.</summary>
    public static void Enforce(FilterGroup? filter, bool canNameRoles = false)
    {
        if (filter is not null && !IsValid(filter, canNameRoles))
            throw new RefusedException(Refusal.InvalidFilter);
    }

    /// <summary>Refuses with <see cref="Refusal.InvalidFilter" /> a filter <see cref="IsValid" />, told <paramref name="canNameRoles" />, turns down or one of projects, where only tasks are narrowed.</summary>
    public static void EnforceTasks(FilterGroup? filter, bool canNameRoles = false)
    {
        Enforce(filter, canNameRoles);
        if (filter?.Of == FilterOf.Projects)
            throw new RefusedException(Refusal.InvalidFilter);
    }

    /// <summary>Refuses with <see cref="Refusal.InvalidFilter" /> a filter <see cref="IsValid" /> turns down or one of tasks, where only projects are narrowed.</summary>
    public static void EnforceProjects(FilterGroup? filter)
    {
        Enforce(filter);
        if (filter?.Of == FilterOf.Tasks)
            throw new RefusedException(Refusal.InvalidFilter);
    }

    /// <summary>
    ///     Whether <paramref name="filter" /> is within the limits and every condition is of the filter's kind and compares what its field takes: a Template role in place of a person or team
    ///     only when <paramref name="canNameRoles" /> says so.
    /// </summary>
    public static bool IsValid(FilterGroup filter, bool canNameRoles = false)
    {
        int parts = 0;
        return Enum.IsDefined(filter.Of) && Check(filter, 1);

        bool Check(FilterGroup group, int depth)
        {
            if (depth > MAX_DEPTH || group.Conditions is null || group.Groups is null)
                return false;

            parts += group.Conditions.Count + group.Groups.Count;
            return parts <= MAX_PARTS
                   && group.Conditions.All(condition => IsValidCondition(condition, canNameRoles) && FilterFields.Of(condition.Field) == filter.Of)
                   && group.Groups.All(inner => inner is not null && Check(inner, depth + 1));
        }
    }

    private static bool IsValidCondition(FilterCondition? condition, bool canNameRoles)
    {
        if (condition?.Values is not { } values || !Enum.IsDefined(condition.Field) || !FilterFields.OperatorsOf(condition).Contains(condition.Operator))
            return false;

        if (values.Count > MAX_VALUES || condition.CustomName?.Length > MAX_VALUE_LENGTH || values.Any(value => value is null || value.Length > MAX_VALUE_LENGTH))
            return false;

        if (condition.HasNone && FilterFields.KindOf(condition) != FilterFieldKind.Choice)
            return false;

        if (condition.Date is { } date && (!Enum.IsDefined(date.Kind) || date.IsBackwards))
            return false;

        Func<string, bool> isValue = FilterFields.ShapeOf(condition).ValueType switch
        {
            FilterValueType.Duration => IsDuration,
            FilterValueType.Status => IsName<WorkStatus>,
            FilterValueType.ReviewState => IsName<ReviewState>,
            FilterValueType.DueVersusRequested => IsName<DueVersusRequested>,
            FilterValueType.ExpectedOutcome => IsName<ExpectedOutcome>,
            FilterValueType.ProjectKind => IsName<ProjectKind>,
            FilterValueType.StatusUpdateValue => IsName<StatusUpdateValue>,
            FilterValueType.Person or FilterValueType.Team => value => value == FilterValues.ME || IsId(value) || canNameRoles && FilterValues.RoleIdOf(value) is not null,
            FilterValueType.Project or FilterValueType.Section or FilterValueType.Tag or FilterValueType.Task or FilterValueType.Form => IsId,
            _ => _ => true,
        };
        return values.All(isValue);
    }

    private static bool IsName<T>(string value) where T : struct, Enum => Enum.TryParse(value, out T parsed) && Enum.IsDefined(parsed);

    private static bool IsDuration(string value) => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int seconds) && Duration.IsValid(seconds);

    private static bool IsId(string value) => long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _);
}
