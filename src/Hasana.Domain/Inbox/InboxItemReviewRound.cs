using Hasana.Domain.Reviews;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Inbox;

/// <summary>A Review round an Inbox item is about.</summary>
[PrimaryKey(nameof(InboxItemId), nameof(ReviewRoundId))]
[Index(nameof(ReviewRoundId))]
public sealed class InboxItemReviewRound
{
    public long InboxItemId { get; set; }

    public long ReviewRoundId { get; set; }

    public InboxItem InboxItem { get; set; } = null!;

    public ReviewRound ReviewRound { get; set; } = null!;
}
