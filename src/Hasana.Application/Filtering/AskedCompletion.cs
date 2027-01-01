using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Filtering;

/// <summary>Whether a filter asks for completed tasks, which then show whatever the completion filter beside it says.</summary>
public static class AskedCompletion
{
    /// <summary>The completion filter that applies beside <paramref name="where" /> where a person chose <paramref name="chosen" />.</summary>
    public static TaskFilter Applied(TaskFilter chosen, FilterGroup? where) => IsIn(where) ? TaskFilter.All : chosen;

    /// <summary>Whether <paramref name="where" /> shows completed tasks that <paramref name="chosen" /> alone may hide.</summary>
    public static bool IsOver(TaskFilter chosen, FilterGroup? where) => Applied(chosen, where) != chosen;

    /// <summary>Whether a condition of the outermost group of <paramref name="where" />, which every task has to meet, asks for a completed status or a day of completion.</summary>
    private static bool IsIn(FilterGroup? where) => where is { IsEvery: true } && where.Conditions.Any(IsAskedBy);

    private static bool IsAskedBy(FilterCondition condition) => !condition.IsUnavailable && !condition.IsUnanswered && condition.Field switch
    {
        FilterField.Status => condition.Operator == FilterOperator.Is && condition.Values.Any(value => Enum.TryParse(value, out WorkStatus status) && status.IsClosed()),
        FilterField.CompletedOn => condition.Operator is not (FilterOperator.IsNot or FilterOperator.IsEmpty),
        _ => false,
    };
}
