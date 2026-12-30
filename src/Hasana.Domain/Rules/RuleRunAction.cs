using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Rules;

/// <summary>What became of one action in a <see cref="RuleRun" />.</summary>
[PrimaryKey(nameof(RunId), nameof(Position))]
public sealed class RuleRunAction : RuleEffectBase
{
    public const int MAX_REASON_LENGTH = 60;

    public long RunId { get; set; }

    /// <summary>The name of the reason the action was skipped for; null for one that was done.</summary>
    [StringLength(MAX_REASON_LENGTH)]
    public string? SkippedFor { get; set; }

    /// <summary>What there is to say about the action that was done; null for nothing and for one that was skipped.</summary>
    public RuleRunNote? Note { get; set; }

    public RuleRun Run { get; set; } = null!;

    /// <summary>The place of <paramref name="action" /> in a run that has yet to come to it, skipped until then for the reason named <paramref name="skippedFor" />.</summary>
    public static RuleRunAction Of(RuleAction action, string skippedFor) => new() { Position = action.Position, Effect = action.Effect, SkippedFor = skippedFor };
}
