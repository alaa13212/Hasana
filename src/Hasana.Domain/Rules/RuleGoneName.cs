using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Rules;

/// <summary>What a section, task, Form or project that a <see cref="Rule" /> named was called when it was removed for good, or the Template role that a Rule of a project made from a template still names.</summary>
[PrimaryKey(nameof(Thing), nameof(ThingId), nameof(ProjectId))]
[Index(nameof(ProjectId))]
public sealed class RuleGoneName
{
    public RuleThing Thing { get; set; }

    public long ThingId { get; set; }

    /// <summary>The id of the project the thing was in, of the project itself, or of the one whose Rule names the role; one that was purged has a <see cref="RuleGoneProject" />.</summary>
    public long ProjectId { get; set; }

    /// <summary>Whether a team filled the Template role; false for one nobody filled and for any other thing.</summary>
    public bool IsFilledByTeam { get; set; }

    [StringLength(TaskItem.MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;
}
