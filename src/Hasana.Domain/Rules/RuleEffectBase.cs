using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Rules;

/// <summary>What an action does, at its place in a Rule.</summary>
public abstract class RuleEffectBase
{
    /// <summary>Where the action stands in its Rule, counting from 1.</summary>
    public int Position { get; set; }

    public RuleActionKind Kind { get; private set; }

    /// <summary>The id of the section to move to; null for another kind, and once that section was removed.</summary>
    public long? SectionId { get; private set; }

    /// <summary>The status to set; null for another kind.</summary>
    public WorkStatus? Status { get; private set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Global -- Entity Framework sets it.
    public Section? Section { get; set; }

    /// <summary>What the action does.</summary>
    [NotMapped]
    public RuleEffect Effect
    {
        get => new(Kind, SectionId, Status);
        protected init => (Kind, SectionId, Status) = (value.Kind, value.SectionId, value.Status);
    }
}
