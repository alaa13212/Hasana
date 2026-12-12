using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Reviews;

/// <summary>One submission of the work for review, with the verdicts given on it.</summary>
[Index(nameof(ReviewId), nameof(Number), IsUnique = true)]
public sealed class ReviewRound
{
    public long Id { get; set; }

    public long ReviewId { get; set; }

    /// <summary>The place of the round in its review, counting from 1.</summary>
    public int Number { get; set; }

    public DateTimeOffset SubmittedAt { get; set; }

    /// <summary>When a status set by hand ended the round; null while it takes verdicts.</summary>
    public DateTimeOffset? EndedAt { get; set; }

    public List<ReviewVerdict> Verdicts { get; set; } = new();

    public WorkReview Review { get; set; } = null!;
}
