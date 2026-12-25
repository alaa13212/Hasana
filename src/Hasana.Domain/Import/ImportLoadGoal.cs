using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Import;

/// <summary>A crawled goal a load brings in, and whether it already has.</summary>
[PrimaryKey(nameof(LoadId), nameof(GoalId))]
public sealed class ImportLoadGoal
{
    public long LoadId { get; set; }

    /// <summary>The id of the crawled Asana goal.</summary>
    public long GoalId { get; set; }

    /// <summary>The id of the team the goal goes to, as its Goal team row stood when the load started; null for one that becomes an Organisation goal.</summary>
    public long? TeamId { get; set; }

    /// <summary>Where the goal stands among the load's goals, counting from 1.</summary>
    public int Position { get; set; }

    public bool IsDone { get; set; }

    public ImportLoad Load { get; set; } = null!;

    public AsanaGoal Goal { get; set; } = null!;

    public Team? Team { get; set; }
}
