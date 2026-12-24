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

    public RuleActionKind Kind { get; set; }

    /// <summary>The id of the section to move to; null for another kind, and once that section was removed.</summary>
    public long? SectionId { get; set; }

    /// <summary>The status to set; null for another kind.</summary>
    public WorkStatus? Status { get; set; }

    public Rule Rule { get; set; } = null!;

    public Section? Section { get; set; }
}
