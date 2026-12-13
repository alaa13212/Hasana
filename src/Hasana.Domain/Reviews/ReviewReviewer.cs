using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Reviews;

/// <summary>A person named to review a deliverable, who reads the task for as long as they are.</summary>
[PrimaryKey(nameof(DeliverableId), nameof(PersonId))]
[Index(nameof(PersonId))]
public sealed class ReviewReviewer : IWorkRecord
{
    public long DeliverableId { get; set; }

    public long PersonId { get; set; }

    /// <summary>Whether a rule of the project requires their Approve whatever the approval rule asks.</summary>
    public bool IsRequired { get; set; }

    public Deliverable Deliverable { get; set; } = null!;

    public Person Person { get; set; } = null!;
}
