using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>The Project description before a <see cref="ProjectActivityKind.DescriptionChanged" /> entry and the one after it, as stored.</summary>
[Index(nameof(ActivityId), IsUnique = true)]
public sealed class ProjectDescriptionRevision : IWorkRecord, IDescriptionRevision
{
    public long Id { get; set; }

    public long ActivityId { get; set; }

    [StringLength(TaskItem.MAX_DESCRIPTION_LENGTH)] public string Before { get; set; } = string.Empty;

    [StringLength(TaskItem.MAX_DESCRIPTION_LENGTH)] public string After { get; set; } = string.Empty;

    public ProjectActivity Activity { get; set; } = null!;
}
