using Hasana.Domain.Likes;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Goals;

/// <summary>A person's Like of a goal's Status update.</summary>
[PrimaryKey(nameof(StatusUpdateId), nameof(PersonId))]
[Index(nameof(PersonId))]
public sealed class GoalStatusUpdateLike : ILike
{
    public long StatusUpdateId { get; set; }

    public long PersonId { get; set; }

    public GoalStatusUpdate StatusUpdate { get; set; } = null!;

    public Person Person { get; set; } = null!;
}
