using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Import;

/// <summary>A goal, project, portfolio or task connected in Asana to a goal it contributes to, whether or not the crawl read it.</summary>
[PrimaryKey(nameof(GoalId), nameof(Gid))]
[Index(nameof(Gid))]
public sealed class AsanaGoalConnection
{
    /// <summary>The id of the crawled goal it contributes to.</summary>
    public long GoalId { get; set; }

    /// <summary>The Asana id of what is connected.</summary>
    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string Gid { get; set; } = string.Empty;

    public AsanaGoal Goal { get; set; } = null!;
}
