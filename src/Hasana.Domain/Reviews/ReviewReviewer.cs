using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Reviews;

/// <summary>A person named to review, who reads the task for as long as they are.</summary>
[PrimaryKey(nameof(ReviewId), nameof(PersonId))]
[Index(nameof(PersonId))]
public sealed class ReviewReviewer
{
    public long ReviewId { get; set; }

    public long PersonId { get; set; }

    public WorkReview Review { get; set; } = null!;

    public Person Person { get; set; } = null!;
}
