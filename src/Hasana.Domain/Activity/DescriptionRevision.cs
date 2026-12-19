using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Activity;

/// <summary>The description a task had before a <see cref="ActivityKind.DescriptionChanged" /> entry and the one it had after, as stored.</summary>
[Index(nameof(ActivityId), IsUnique = true)]
public sealed class DescriptionRevision : IWorkRecord, IDescriptionRevision
{
    public long Id { get; set; }

    public long ActivityId { get; set; }

    [StringLength(TaskItem.MAX_DESCRIPTION_LENGTH)] public string Before { get; set; } = string.Empty;

    [StringLength(TaskItem.MAX_DESCRIPTION_LENGTH)] public string After { get; set; } = string.Empty;

    public TaskActivity Activity { get; set; } = null!;
}
