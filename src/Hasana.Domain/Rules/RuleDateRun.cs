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
}
