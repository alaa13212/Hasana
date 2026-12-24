using Hasana.Domain.Positions;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Rules;

/// <summary>One thing a <see cref="Rule" /> does to the task that started it.</summary>
[Index(nameof(RuleId), nameof(Position))]
public sealed class RuleAction : IWorkRecord, IPositioned
{
    public long Id { get; set; }

    public long RuleId { get; set; }

    /// <summary>Where the action stands in its Rule, counting from 1.</summary>
    public int Position { get; set; }

    public RuleActionKind Kind { get; private set; }

    /// <summary>The id of the section to move to; null for another kind, and once that section was removed.</summary>
    public long? SectionId { get; private set; }

    /// <summary>The status to set; null for another kind.</summary>
    public WorkStatus? Status { get; private set; }

    public Rule Rule { get; set; } = null!;

    public Section? Section { get; set; }

    /// <summary>What the action does.</summary>
    public RuleEffect Effect => new(Kind, SectionId, Status);

    /// <summary>An action that does <paramref name="effect" />.</summary>
    public static RuleAction Of(RuleEffect effect) => new() { Kind = effect.Kind, SectionId = effect.SectionId, Status = effect.Status };
}
