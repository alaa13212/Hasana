using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Rules;

/// <summary>What a section of a project or a person, task, Form, Custom field, project or deliverable kind that a <see cref="Rule" /> named was called when it was removed for good, or the Template role that a Rule of a project made from a template still names.</summary>
[PrimaryKey(nameof(Thing), nameof(ThingId), nameof(ProjectId))]
[Index(nameof(ProjectId))]
public sealed class RuleGoneName
{
    /// <summary>The <see cref="ProjectId" /> of a section of a person and of a deliverable kind, which are in no project.</summary>
    public const long NO_PROJECT = 0;

    public RuleThing Thing { get; set; }

    public long ThingId { get; set; }

    /// <summary>The id of the project the thing was in, or <see cref="NO_PROJECT" />, of the project itself, or of the one whose Rule names the role; one that was purged has a <see cref="RuleGoneProject" />.</summary>
    public long ProjectId { get; set; }

    /// <summary>What filled the Template role; <see cref="RoleFilling.Nobody" /> for any other thing.</summary>
    public RoleFilling RoleFilling { get; set; }

    [StringLength(TaskItem.MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;
}
