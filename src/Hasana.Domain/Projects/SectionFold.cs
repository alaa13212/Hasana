using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>A section of a project a person keeps folded in the List; nobody else sees it.</summary>
[PrimaryKey(nameof(PersonId), nameof(SectionId))]
public sealed class SectionFold
{
    public long PersonId { get; set; }

    public long SectionId { get; set; }

    public Person Person { get; set; } = null!;

    public Section Section { get; set; } = null!;
}
