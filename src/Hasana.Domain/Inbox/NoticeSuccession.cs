using System.Collections.Frozen;

namespace Hasana.Domain.Inbox;

/// <summary>Which earlier Inbox items a notice takes the place of: those in which Hasana reminded the same person of the same thing, that asked them to review the same round before its files changed, or that told them of an earlier comment on the same task.</summary>
public static class NoticeSuccession
{
    private static readonly NoticeKind[] STATUS_UPDATE = [NoticeKind.StatusUpdateDue, NoticeKind.StatusLate, NoticeKind.OwedStatusLate];
    private static readonly NoticeKind[] REVIEW = [NoticeKind.ReviewDueSoon, NoticeKind.ReviewLate];
    private static readonly NoticeKind[] TEAM_REVIEW = [NoticeKind.TeamReviewDueSoon, NoticeKind.TeamReviewLate];
    private static readonly NoticeKind[] DECISION = [NoticeKind.DecisionDueSoon, NoticeKind.DecisionLate];
    private static readonly NoticeKind[] TEAM_DECISION = [NoticeKind.TeamDecisionDueSoon, NoticeKind.TeamDecisionLate];
    private static readonly NoticeKind[] DUE_DATE = [NoticeKind.TaskDue, NoticeKind.TaskLate];

    private static readonly FrozenDictionary<NoticeKind, NoticeKind[]> REPLACED = new Dictionary<NoticeKind, NoticeKind[]>
    {
        { NoticeKind.StatusUpdateDue, STATUS_UPDATE },
        { NoticeKind.StatusLate, STATUS_UPDATE },
        { NoticeKind.OwedStatusLate, STATUS_UPDATE },
        { NoticeKind.ReviewDueSoon, REVIEW },
        { NoticeKind.ReviewLate, REVIEW },
        { NoticeKind.ReviewFilesChanged, [NoticeKind.ReviewRequested, NoticeKind.ReviewFilesChanged] },
        { NoticeKind.TeamReviewDueSoon, TEAM_REVIEW },
        { NoticeKind.TeamReviewLate, TEAM_REVIEW },
        { NoticeKind.ReviewLateForAuthor, [NoticeKind.ReviewLateForAuthor] },
        { NoticeKind.DecisionDueSoon, DECISION },
        { NoticeKind.DecisionLate, DECISION },
        { NoticeKind.TeamDecisionDueSoon, TEAM_DECISION },
        { NoticeKind.TeamDecisionLate, TEAM_DECISION },
        { NoticeKind.DecisionLateForAuthor, [NoticeKind.DecisionLateForAuthor] },
        { NoticeKind.MilestoneLate, [NoticeKind.MilestoneLate] },
        { NoticeKind.PastTargetFinish, [NoticeKind.PastTargetFinish] },
        { NoticeKind.TaskDue, DUE_DATE },
        { NoticeKind.TaskLate, DUE_DATE },
        { NoticeKind.TaskCommented, [NoticeKind.TaskCommented] },
        { NoticeKind.GoalStatusUpdateDue, [NoticeKind.GoalStatusUpdateDue] },
        { NoticeKind.GoalPeriodEnding, [NoticeKind.GoalPeriodEnding] },
        { NoticeKind.GoalPeriodEndingWithUpdateDue, [NoticeKind.GoalStatusUpdateDue, NoticeKind.GoalPeriodEnding, NoticeKind.GoalPeriodEndingWithUpdateDue] },
    }.ToFrozenDictionary();

    /// <summary>The kinds of the items a notice of <paramref name="kind" /> takes the place of; none for a kind that always stands beside the others.</summary>
    public static IReadOnlyList<NoticeKind> KindsReplacedBy(NoticeKind kind) => REPLACED.GetValueOrDefault(kind, []);

    /// <summary>Whether <paramref name="later" /> tells the recipient of <paramref name="earlier" /> of all that one is about: the same task, or else project or goal, and every round it names.</summary>
    public static bool IsReplacedBy(InboxItem earlier, InboxItem later) =>
        KindsReplacedBy(later.Kind).Contains(earlier.Kind)
        && earlier.RecipientId == later.RecipientId
        && earlier.TaskId == later.TaskId
        && (later.TaskId is not null || (earlier.ProjectId == later.ProjectId && earlier.GoalId == later.GoalId))
        && earlier.ReviewRounds.All(round => later.ReviewRounds.Any(other => other.ReviewRoundId == round.ReviewRoundId))
        && earlier.DecisionRounds.All(round => later.DecisionRounds.Any(other => other.DecisionRoundId == round.DecisionRoundId));
}
