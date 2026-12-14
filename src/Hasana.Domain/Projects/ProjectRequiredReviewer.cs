using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>A person whose Approve every Work review of the project's tasks takes.</summary>
[PrimaryKey(nameof(ProjectId), nameof(PersonId))]
public sealed class ProjectRequiredReviewer : IWorkRecord
{
    public long ProjectId { get; set; }

    public long PersonId { get; set; }

    public Project Project { get; set; } = null!;

    public Person Person { get; set; } = null!;
}
