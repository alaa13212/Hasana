using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Import;

/// <summary>A goal of the picked Asana workspace as the latest finished crawl read it.</summary>
[Index(nameof(Gid), IsUnique = true)]
public sealed class AsanaGoal
{
    public long Id { get; set; }

    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string Gid { get; set; } = string.Empty;

    [StringLength(AsanaImport.MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>The id of the Goal team row the goal goes with; null for one that becomes an Organisation goal.</summary>
    public long? GoalTeamId { get; set; }

    public AsanaGoalTeam? GoalTeam { get; set; }

    /// <summary>What was connected to the goal in Asana when Asana last shared it.</summary>
    public List<AsanaGoalConnection> Connections { get; set; } = new();
}
