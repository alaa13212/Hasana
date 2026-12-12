using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>A project a person keeps in their own side navigation.</summary>
[PrimaryKey(nameof(PersonId), nameof(ProjectId))]
public sealed class ProjectPin
{
    public long PersonId { get; set; }

    public long ProjectId { get; set; }

    public Person Person { get; set; } = null!;

    public Project Project { get; set; } = null!;
}
