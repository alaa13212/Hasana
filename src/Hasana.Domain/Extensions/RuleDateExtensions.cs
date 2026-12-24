using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Extensions;

/// <summary>What the dates Rules start on are.</summary>
public static class RuleDateExtensions
{
    /// <summary>The value of <paramref name="date" /> on <paramref name="task" />; null when it has none.</summary>
    public static DateOnly? Of(this RuleDate date, TaskItem task) => date switch
    {
        RuleDate.Due => task.DueDate,
        RuleDate.Start => task.StartDate,
        RuleDate.Requested => task.RequestedDate,
        _ => throw new ArgumentOutOfRangeException(nameof(date), date, null),
    };
}
