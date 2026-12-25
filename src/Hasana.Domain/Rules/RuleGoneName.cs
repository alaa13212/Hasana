using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Rules;

/// <summary>What a section or an option of a Custom field was called when it was removed, for the Rules that still name it.</summary>
[PrimaryKey(nameof(Thing), nameof(ThingId))]
public sealed class RuleGoneName
{
    public RuleThing Thing { get; set; }

    public long ThingId { get; set; }

    /// <summary>The id of the project the thing was in.</summary>
    public long ProjectId { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    public Project Project { get; set; } = null!;
}
