using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Rules;

/// <summary>That a Rule led to a task having a date: it made the task or set the date, or set off the Rule that did.</summary>
[PrimaryKey(nameof(TaskId), nameof(Date), nameof(On), nameof(RuleId))]
[Index(nameof(RuleId))]
public sealed class RuleDateCause
{
    public long RuleId { get; set; }

    public long TaskId { get; set; }

    /// <summary>Which date of the task it is.</summary>
    public RuleDate Date { get; set; }

    /// <summary>The date's value.</summary>
    public DateOnly On { get; set; }
}
