using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Import;

/// <summary>A Goal team row: a team of the picked Asana workspace that has goals there, with the Hasana team a workspace admin sends those goals to.</summary>
[Index(nameof(Gid), IsUnique = true)]
public sealed class AsanaGoalTeam
{
    public long Id { get; set; }

    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string Gid { get; set; } = string.Empty;

    [StringLength(AsanaImport.MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>The id of the Hasana team a workspace admin chose for the goals; null until one did.</summary>
    public long? TeamId { get; set; }

    public Team? Team { get; set; }
}
