using Hasana.Domain.Positions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Rules;

/// <summary>One thing a <see cref="Rule" /> does to the task that started it.</summary>
[Index(nameof(RuleId), nameof(Position))]
public sealed class RuleAction : RuleEffectBase, IWorkRecord, IPositioned
{
    public long Id { get; set; }

    public long RuleId { get; set; }

    public Rule Rule { get; set; } = null!;

    /// <summary>An action that does <paramref name="effect" />.</summary>
    public static RuleAction Of(RuleEffect effect) => new() { Effect = effect };
}
