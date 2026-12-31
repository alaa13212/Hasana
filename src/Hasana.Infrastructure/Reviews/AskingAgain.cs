using Hasana.Domain.Reviews;

namespace Hasana.Infrastructure.Reviews;

/// <summary>The person with <paramref name="AuthorId" /> asking for the next round of a deliverable of the task of <paramref name="Reviewed" />.</summary>
internal readonly record struct AskingAgain(ReviewedTask Reviewed, Deliverable Deliverable, long AuthorId)
{
    /// <summary>Whose own work the deliverable is.</summary>
    public OwnWork Work => new(Reviewed.Task, Reviewed.Reviews.ExpectedAs(Deliverable));
}
