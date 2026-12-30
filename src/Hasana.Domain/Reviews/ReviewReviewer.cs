using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Reviews;

/// <summary>A person named to review a deliverable, who reads the task for as long as they are.</summary>
[PrimaryKey(nameof(DeliverableId), nameof(PersonId))]
[Index(nameof(PersonId))]
public sealed class ReviewReviewer : IWorkRecord, IReminded
{
    public long DeliverableId { get; set; }

    public long PersonId { get; set; }

    /// <summary>Whether a rule of the project requires their Approve whatever the approval rule asks.</summary>
    public bool IsRequired { get; set; }

    /// <summary>The id of the Required reviewer they took the review over from; null for none.</summary>
    public long? StandsInForId { get; set; }

    /// <summary>The team that routed this reviewer; null when named directly.</summary>
    public long? TeamId { get; set; }

    /// <summary>Whether the deliverable waits for their verdict.</summary>
    public bool IsAwaited { get; set; }

    /// <summary>The date the person was last reminded is near; null until they are.</summary>
    public DateOnly? DueSoonRemindedFor { get; set; }

    /// <summary>The date the person was last told has passed; null until they are.</summary>
    public DateOnly? LateRemindedFor { get; set; }

    public Deliverable Deliverable { get; set; } = null!;

    public Person Person { get; set; } = null!;

    /// <summary>The Required reviewer with <see cref="StandsInForId" />.</summary>
    public Person? StandsInFor { get; set; }

    public Team? Team { get; set; }

    /// <summary>Whether their account is deactivated, for one whose <see cref="Person" /> is loaded.</summary>
    public bool IsDeactivated => Person is { IsDeactivated: true };
}
