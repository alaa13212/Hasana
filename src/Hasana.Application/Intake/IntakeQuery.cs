using Hasana.Application.Filtering;
using Hasana.Domain.Projects;

namespace Hasana.Application.Intake;

/// <summary>What opening a team's Intake page asks.</summary>
public sealed class IntakeQuery
{
    public long TeamId { get; set; }

    /// <summary>The filter builder's conditions; null for none.</summary>
    public FilterGroup? Where { get; set; }

    /// <summary>How to order the tasks waiting; the oldest first for <see cref="TaskSort.Position" />.</summary>
    public TaskSort Sort { get; set; }

    public bool IsSortDescending { get; set; }
}
