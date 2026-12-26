using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Rules;

/// <summary>That a Rule started for one date of a task, counted as its trigger said then.</summary>
[PrimaryKey(nameof(RuleId), nameof(TaskId), nameof(Date), nameof(On), nameof(Offset), nameof(Unit))]
[Index(nameof(TaskId))]
public sealed class RuleDateRun
{
    public long RuleId { get; set; }

    public long TaskId { get; set; }

    /// <summary>Which date of the task it was.</summary>
    public RuleDate Date { get; set; }

    /// <summary>The date's value.</summary>
    public DateOnly On { get; set; }

    /// <summary>The <see cref="RuleDay.Offset" /> of the trigger.</summary>
    public int Offset { get; set; }

    /// <summary>The <see cref="RuleDay.Unit" /> of the trigger.</summary>
    public RuleDayUnit Unit { get; set; }

    /// <summary>The run of <paramref name="rule" /> for the date <paramref name="task" /> has now; null when the Rule counts from none or the task has none.</summary>
    public static RuleDateRun? For(Rule rule, TaskItem task) =>
        rule.TriggerDate is { } date && date.Of(task) is { } on ? For(rule, new CountedDate(task.Id, on)) : null;

    /// <summary>The run of <paramref name="rule" /> for <paramref name="counted" />, the value of its date; null when the Rule counts from no date.</summary>
    public static RuleDateRun? For(Rule rule, CountedDate counted) =>
        rule.Trigger is { Date: { } date, Day: { } day } ? new RuleDateRun { RuleId = rule.Id, TaskId = counted.TaskId, Date = date, On = counted.On, Offset = day.Offset, Unit = day.Unit } : null;

    /// <summary>Whether <paramref name="other" /> is of the same Rule, task, date and day.</summary>
    public bool IsSameAs(RuleDateRun other) => (RuleId, TaskId, Date, On, Offset, Unit) == (other.RuleId, other.TaskId, other.Date, other.On, other.Offset, other.Unit);
}
