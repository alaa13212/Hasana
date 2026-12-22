using System.ComponentModel.DataAnnotations;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Agents;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.Import;
using Hasana.Domain.People;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Inbox;

/// <summary>A notice in one person's Inbox, new until they see it, and put away by snoozing or archiving it.</summary>
[Index(nameof(RecipientId), nameof(Queue), nameof(CreatedAt))]
public sealed class InboxItem
{
    private static readonly TimeSpan THREE_HOURS = TimeSpan.FromHours(3);
    private static readonly TimeSpan ONE_DAY = TimeSpan.FromDays(1);
    private static readonly TimeSpan ONE_WEEK = TimeSpan.FromDays(7);

    public long Id { get; set; }

    public long RecipientId { get; set; }

    /// <summary>The queue the item lands in, which follows from its kind.</summary>
    public InboxQueue Queue { get; set; }

    public NoticeKind Kind { get; set; }

    /// <summary>The id of the person whose change produced the notice, for a departure the one who left, for a passed triage target the task's requester or first recipient, for an infected file whoever uploaded it, for an ended crawl or a mapping that awaits sign-off whoever started it, for a row sent back the signer, or for a reminder of a date the round's Author.</summary>
    public long ActorId { get; set; }

    /// <summary>Whether the actor's agent made the change for them.</summary>
    public bool IsByAgent { get; set; }

    /// <summary>The task the notice is about; null for a notice about a new connection, a departure or a crawl.</summary>
    public long? TaskId { get; set; }

    /// <summary>The id of the new connection the notice is about; null for any other kind.</summary>
    public long? AgentConnectionId { get; set; }

    /// <summary>The id of the comment that mentions the recipient or their team, or asks the recipient a question; null when no comment does.</summary>
    public long? CommentId { get; set; }

    /// <summary>The id of the team mentioned, whose Intake the task landed in, whose triage target passed, asked to review or decide, or that was left; null for any other kind.</summary>
    public long? TeamId { get; set; }

    /// <summary>The name of the file found to hold malware; null for any other kind.</summary>
    [StringLength(Attachment.MAX_NAME_LENGTH)] public string? FileName { get; set; }

    /// <summary>How many items Asana did not share with a finished crawl; null when it shared all and for any other kind.</summary>
    public int? RefusedItems { get; set; }

    /// <summary>How many rows of the Asana project mapping await the recipient; null for any other kind.</summary>
    public int? MappingRows { get; set; }

    /// <summary>The id of the Asana project whose row was sent back; null for any other kind.</summary>
    public long? AsanaProjectId { get; set; }

    /// <summary>The id of the project the recipient was named owner or added a member of, was given access to, or whose description mentions the recipient; null for any other kind.</summary>
    public long? ProjectId { get; set; }

    /// <summary>The id of the portfolio the recipient was added a member of or given access to; null for any other kind.</summary>
    public long? PortfolioId { get; set; }

    /// <summary>The id of the Access request the item is about; null for any other kind.</summary>
    public long? AccessRequestId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When the recipient saw the item; null while it is new.</summary>
    public DateTimeOffset? SeenAt { get; set; }

    /// <summary>Until when the item is put away; null for an item that is not snoozed.</summary>
    public DateTimeOffset? SnoozedUntil { get; set; }

    /// <summary>When the recipient archived the item; null while it stands.</summary>
    public DateTimeOffset? ArchivedAt { get; set; }

    public Person Recipient { get; set; } = null!;

    public Person Actor { get; set; } = null!;

    public TaskItem? Task { get; set; }

    public AgentConnection? AgentConnection { get; set; }

    public Comment? Comment { get; set; }

    public Team? Team { get; set; }

    public AsanaProject? AsanaProject { get; set; }

    public Project? Project { get; set; }

    /// <summary>The portfolio the notice is about, whose deletion takes the item with it.</summary>
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public Portfolio? Portfolio { get; set; }

    /// <summary>The Access request the notice is about, whose deletion takes the item with it.</summary>
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public AccessRequest? AccessRequest { get; set; }

    /// <summary>The Review rounds the item is about.</summary>
    public List<InboxItemReviewRound> ReviewRounds { get; set; } = new();

    /// <summary>The Decision rounds the item is about.</summary>
    public List<InboxItemDecisionRound> DecisionRounds { get; set; } = new();

    /// <summary>Whether the recipient has not yet seen the item.</summary>
    public bool IsNew => SeenAt is null;

    /// <summary>Whether the item is about a mention in the task's description.</summary>
    public bool IsInDescription => Kind is NoticeKind.MentionedYou or NoticeKind.MentionedYourTeam && CommentId is null;

    /// <summary>The queue a notice of <paramref name="kind" /> lands in for a recipient with <paramref name="stake" /> in its task.</summary>
    public static InboxQueue QueueOf(NoticeKind kind, NoticeStake stake)
    {
        (InboxQueue queue, NoticeStake waiting) = RouteOf(kind);
        return (stake & waiting) != NoticeStake.None ? InboxQueue.WaitingOnOthers : queue;
    }

    /// <summary>Notes that the recipient saw the item at <paramref name="now" />.</summary>
    public void MarkSeen(DateTimeOffset now) => SeenAt ??= now;

    /// <summary>Puts the item away for <paramref name="period" /> from <paramref name="now" />, when it comes back as new.</summary>
    public void Snooze(DateTimeOffset now, SnoozePeriod period)
    {
        SnoozedUntil = now + DurationOf(period);
        SeenAt = null;
    }

    /// <summary>Archives the item at <paramref name="now" />.</summary>
    public void Archive(DateTimeOffset now) => ArchivedAt ??= now;

    /// <summary>Makes the item new again as of <paramref name="now" />, back in its queue.</summary>
    public void Renew(DateTimeOffset now)
    {
        CreatedAt = now;
        SeenAt = null;
        Restore();
    }

    /// <summary>Puts a snoozed or archived item back in its queue.</summary>
    public void Restore()
    {
        SnoozedUntil = null;
        ArchivedAt = null;
    }

    /// <summary>The queue of <paramref name="kind" />, and who gets it in <see cref="InboxQueue.WaitingOnOthers" /> instead.</summary>
    private static (InboxQueue Queue, NoticeStake Waiting) RouteOf(NoticeKind kind) => kind switch
    {
        NoticeKind.Assigned or NoticeKind.StatusUpdateDue => (InboxQueue.AssignedToMe, NoticeStake.None),
        NoticeKind.LandedInIntake or NoticeKind.LeftTeam or NoticeKind.TriageTargetPassed or NoticeKind.TeamReviewRequested or NoticeKind.TeamDecisionRequested
            or NoticeKind.TeamReviewDueSoon or NoticeKind.TeamReviewLate or NoticeKind.TeamDecisionDueSoon or NoticeKind.TeamDecisionLate or NoticeKind.AccessRequested => (InboxQueue.TeamIntake, NoticeStake.None),
        NoticeKind.ReviewRequested or NoticeKind.DecisionRequested or NoticeKind.ReviewDueSoon or NoticeKind.ReviewLate or NoticeKind.DecisionDueSoon
            or NoticeKind.DecisionLate => (InboxQueue.ReviewsForMe, NoticeStake.None),
        NoticeKind.ReviewApproved or NoticeKind.ReviewChangesRequested or NoticeKind.ReviewRejected or NoticeKind.ReviewCommented or NoticeKind.ReviewHanded
            or NoticeKind.ReviewDeclined or NoticeKind.DecisionMade or NoticeKind.DecisionRevisionAsked or NoticeKind.ProposalDeclined or NoticeKind.PullRequestApproved
            or NoticeKind.PullRequestChangesRequested or NoticeKind.PullRequestClosed or NoticeKind.QuestionAnswered => (InboxQueue.Activity, NoticeStake.Requester | NoticeStake.Assignee),
        NoticeKind.QuestionAsked or NoticeKind.Declined or NoticeKind.MergedAsDuplicate or NoticeKind.DueDateChanged or NoticeKind.DueDateChangeUndone or NoticeKind.DueDateExtendedPastRequested
            or NoticeKind.WorkRejected or NoticeKind.ClosedAsRejected => (InboxQueue.Activity, NoticeStake.Requester),
        NoticeKind.BlockingTaskCompleted => (InboxQueue.WaitingOnOthers, NoticeStake.None),
        _ => (InboxQueue.Activity, NoticeStake.None),
    };

    private static TimeSpan DurationOf(SnoozePeriod period) => period switch
    {
        SnoozePeriod.ThreeHours => THREE_HOURS,
        SnoozePeriod.OneDay => ONE_DAY,
        SnoozePeriod.OneWeek => ONE_WEEK,
        _ => throw new ArgumentOutOfRangeException(nameof(period)),
    };
}
