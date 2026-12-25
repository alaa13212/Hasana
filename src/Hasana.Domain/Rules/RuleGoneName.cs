using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Rules;

/// <summary>What a section, task or project that a <see cref="Rule" /> named was called when it was removed for good, or a Template role one names that nobody filled.</summary>
[PrimaryKey(nameof(Thing), nameof(ThingId), nameof(ProjectId))]
[Index(nameof(ProjectId))]
public sealed class RuleGoneName
{
    public RuleThing Thing { get; set; }

    public long ThingId { get; set; }

    /// <summary>The id of the project the thing was in, of the project itself, or of the one made without filling the role; one that was purged has a <see cref="RuleGoneProject" />.</summary>
    public long ProjectId { get; set; }

    [StringLength(TaskItem.MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;
}
