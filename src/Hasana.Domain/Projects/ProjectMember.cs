using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>A person added to a project, who may read it and its tasks whatever its visibility.</summary>
[PrimaryKey(nameof(ProjectId), nameof(PersonId))]
[Index(nameof(PersonId))]
public sealed class ProjectMember : IWorkRecord
{
    public long ProjectId { get; set; }

    public long PersonId { get; set; }

    public Project Project { get; set; } = null!;

    public Person Person { get; set; } = null!;
}
