using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Capacity;

/// <summary>The Weekly capacity one member has for one measure in place of the workspace default.</summary>
[Index(nameof(PersonId), nameof(Kind), nameof(FieldName), IsUnique = true)]
public sealed class WeeklyCapacityOverride : WeeklyCapacityBase
{
    public long PersonId { get; set; }

    public Person Person { get; set; } = null!;

    /// <summary>Whether someone with <paramref name="rights" /> to a team the member is in, which a workspace admin and a lead have, may override the member's Weekly capacity.</summary>
    public static bool MayBeSetBy(TeamRights rights) => rights.Has(TeamRight.ManageMembers);
}
