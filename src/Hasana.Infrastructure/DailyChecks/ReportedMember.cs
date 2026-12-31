using Hasana.Domain.DailyChecks;

namespace Hasana.Infrastructure.DailyChecks;

/// <summary>A member of the channel in the report of a Daily check: the Slack account, the name shown, the figures of their tasks, null for one Hasana does not recognise, and whether they posted in the channel that day.</summary>
internal sealed record ReportedMember(string AccountId, string Name, MemberFigures? Figures, bool HasPosted)
{
    /// <summary>Every reason there is to mention them.</summary>
    public MentionReason Reasons => (HasPosted ? MentionReason.None : MentionReason.NoDailyUpdate)
                                    | (Figures is { HasFutureDue: false } ? MentionReason.NoFutureDue : MentionReason.None)
                                    | (Figures is { Overdue: > 0 } ? MentionReason.Overdue : MentionReason.None);
}
