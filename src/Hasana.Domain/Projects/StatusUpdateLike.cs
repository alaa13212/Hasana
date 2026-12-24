using Hasana.Domain.Likes;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>A person's Like of a Status update.</summary>
[PrimaryKey(nameof(StatusUpdateId), nameof(PersonId))]
[Index(nameof(PersonId))]
public sealed class StatusUpdateLike : ILike, IWorkRecord
{
    public long StatusUpdateId { get; set; }

    public long PersonId { get; set; }

    public StatusUpdate StatusUpdate { get; set; } = null!;

    public Person Person { get; set; } = null!;
}
