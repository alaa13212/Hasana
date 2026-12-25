using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Teams;

/// <summary>That a person who was no Guest of a team was removed from it or became its Guest, kept when they join it again.</summary>
[Index(nameof(PersonId), nameof(TeamId))]
public sealed class TeamDeparture
{
    public long Id { get; set; }

    public long TeamId { get; set; }

    public long PersonId { get; set; }

    public DateTimeOffset LeftAt { get; set; }

    public Team Team { get; set; } = null!;

    public Person Person { get; set; } = null!;
}
