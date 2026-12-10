using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Teams;

/// <summary>A person's belonging to one team, with their role in it.</summary>
[PrimaryKey(nameof(TeamId), nameof(PersonId))]
public sealed class TeamMembership
{
    public long TeamId { get; set; }

    public long PersonId { get; set; }

    public TeamRole Role { get; set; }

    public Team Team { get; set; } = null!;

    public Person Person { get; set; } = null!;
}
