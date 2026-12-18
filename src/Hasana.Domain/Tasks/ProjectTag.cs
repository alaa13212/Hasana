using Hasana.Domain.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A tag on a project's list.</summary>
[PrimaryKey(nameof(ProjectId), nameof(TagId))]
[Index(nameof(TagId))]
public sealed class ProjectTag : IWorkRecord
{
    public long ProjectId { get; set; }

    public long TagId { get; set; }

    public Project Project { get; set; } = null!;

    /// <summary>The tag; null while only its id is known.</summary>
    public Tag? Tag { get; set; }
}
