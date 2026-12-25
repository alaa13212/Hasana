using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Rules;

/// <summary>That a Rule led to a task's last landing in the Intake of the team with <see cref="TeamId" />: it sent the task there, or set off the Rule that did.</summary>
[PrimaryKey(nameof(TaskId), nameof(TeamId), nameof(RuleId))]
[Index(nameof(TeamId))]
[Index(nameof(RuleId))]
public sealed class RuleIntakeCause
{
    public long TaskId { get; set; }

    public long TeamId { get; set; }

    public long RuleId { get; set; }
}
