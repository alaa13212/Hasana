using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Rules;

/// <summary>One thing a <see cref="Rule" /> names, however many of its steps do.</summary>
[PrimaryKey(nameof(RuleId), nameof(Thing), nameof(ThingId))]
[Index(nameof(Thing), nameof(ThingId))]
public sealed class RuleNaming : IWorkRecord
{
    public long RuleId { get; set; }

    public RuleThing Thing { get; set; }

    public long ThingId { get; set; }

    /// <summary>Whether the trigger or a condition names it.</summary>
    public bool IsNeededToRun { get; set; }

    /// <summary>Why the Rule could not use it when it was last looked over; null when it could.</summary>
    public RuleFaultReason? Fault { get; set; }

    public Rule Rule { get; set; } = null!;
}
