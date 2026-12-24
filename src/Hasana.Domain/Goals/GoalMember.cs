using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Goals;

/// <summary>A person added to a goal, who may read it whatever its visibility but not change it, and reads nothing connected to it by that alone.</summary>
[PrimaryKey(nameof(GoalId), nameof(PersonId))]
[Index(nameof(PersonId))]
public sealed class GoalMember
{
    public long GoalId { get; set; }

    public long PersonId { get; set; }

    public Goal Goal { get; set; } = null!;

    public Person Person { get; set; } = null!;
}
