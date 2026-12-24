using Hasana.Domain.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A tag that a project has taken off its list at some time, on it again or not.</summary>
[PrimaryKey(nameof(ProjectId), nameof(TagId))]
[Index(nameof(TagId))]
public sealed class FormerProjectTag : IWorkRecord
{
    public long ProjectId { get; set; }

    public long TagId { get; set; }

    public Project Project { get; set; } = null!;

    public Tag Tag { get; set; } = null!;
}
