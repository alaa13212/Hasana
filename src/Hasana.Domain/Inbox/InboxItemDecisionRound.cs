using Hasana.Domain.Reviews;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Inbox;

/// <summary>A Decision round an Inbox item is about.</summary>
[PrimaryKey(nameof(InboxItemId), nameof(DecisionRoundId))]
[Index(nameof(DecisionRoundId))]
public sealed class InboxItemDecisionRound
{
    public long InboxItemId { get; set; }

    public long DecisionRoundId { get; set; }

    public InboxItem InboxItem { get; set; } = null!;

    public DecisionRound DecisionRound { get; set; } = null!;
}
