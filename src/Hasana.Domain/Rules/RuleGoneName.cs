using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Rules;

/// <summary>What a section, task or project that a <see cref="Rule" /> named was called when it was removed for good.</summary>
[PrimaryKey(nameof(Thing), nameof(ThingId))]
[Index(nameof(ProjectId))]
public sealed class RuleGoneName
{
    public RuleThing Thing { get; set; }

    public long ThingId { get; set; }

    /// <summary>The id of the project the thing was in, or of the project itself; one that was purged has a <see cref="RuleGoneProject" />.</summary>
    public long ProjectId { get; set; }

    [StringLength(TaskItem.MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;
}
