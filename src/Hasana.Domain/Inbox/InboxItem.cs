using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Agents;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Hasana.Domain.Goals;
using Hasana.Domain.Import;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.TaskTemplates;
using Hasana.Domain.Teams;
using Hasana.Domain.WizardRounds;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Inbox;

/// <summary>A notice in one person's Inbox, new until they see it or what it is about is dealt with, and put away by snoozing or archiving it; or one kept out of the Inbox, behind the item of its change that asks more, until the Notice channels are done with that item, or for as long as that item may be taken back.</summary>
[Index(nameof(RecipientId), nameof(Queue), nameof(CreatedAt))]
[Index(nameof(CauseId), nameof(TaskId))]
[Index(nameof(RecipientId), nameof(GroupKey))]
[Index(nameof(DailyCheckId))]
public sealed class InboxItem
{
    private static readonly TimeSpan THREE_HOURS = TimeSpan.FromHours(3);
    private static readonly TimeSpan ONE_DAY = TimeSpan.FromDays(1);
    private static readonly TimeSpan ONE_WEEK = TimeSpan.FromDays(7);

    private static readonly Expression<Func<InboxItem, DateTimeOffset, bool>> SNOOZED = (item, now) => item.ArchivedAt == null && item.SnoozedUntil != null && item.SnoozedUntil > now;
    private static readonly Func<InboxItem, DateTimeOffset, bool> IS_SNOOZED = SNOOZED.Compile();

    public long Id { get; set; }

    public long RecipientId { get; set; }

    /// <summary>The queue the item lands in, which follows from its kind.</summary>
    public InboxQueue Queue { get; set; }

    public NoticeKind Kind { get; set; }

    /// <summary>The id of the person whose change produced the notice, for a departure the one who left, for an infected file whoever uploaded it, for an ended crawl or a mapping that awaits sign-off whoever started it, or for a row sent back the signer; null when no person did, as for a date that passed or an Expected deliverable missing again over malware.</summary>
    public long? ActorId { get; set; }

    public ActorKind ActorKind { get; set; }

    /// <summary>The id of the Rule whose change produced the notice, or that skips an action or stopped; null for none.</summary>
    public long? RuleId { get; set; }

    /// <summary>What names the change an item about a task goes back to, the same for all that change and the Rules it set off tell of; null for any other item, one that tells of Appreciations and one kept behind.</summary>
    public Guid? CauseId { get; set; }

    /// <summary>The task the notice is about; null for a notice about a new connection, a departure or a crawl.</summary>
    public long? TaskId { get; set; }

    /// <summary>The id of the new connection the notice is about; null for any other kind.</summary>
    public long? AgentConnectionId { get; set; }

    /// <summary>The id of the comment that mentions the recipient or their team, asks or answers a question, or is the last one the item tells of; null when no comment does.</summary>
    public long? CommentId { get; set; }

    /// <summary>The ids of the other comments an item of <see cref="NoticeKind.TaskCommented" /> joins with the one it tells of, each unread when a later one took its place; empty for any other kind.</summary>
    public long[] OtherCommentIds { get; set; } = [];

    /// <summary>The id of the comment on a Status update the item is about; null when it is about none.</summary>
    public long? StatusUpdateCommentId { get; set; }

    /// <summary>The id of the verdict the item tells of or that mentions the recipient or their team; null for any other kind.</summary>
    public long? VerdictId { get; set; }

    /// <summary>The id of the team mentioned, whose Intake the task landed in or was returned to, whose triage target passed, asked to review or decide, whose Intake a task left for a person, that a task was sent to instead of its assignee, whose Form assigned a task to nobody or took its last Outside request for the day, or that was left; null for any other kind.</summary>
    public long? TeamId { get; set; }

    /// <summary>The id of the person the task was given to; null for a task sent to a team, and for any other kind.</summary>
    public long? GivenToId { get; set; }

    /// <summary>How the task's Due date moved; no move for any other kind.</summary>
    public DateMove DueDateMove { get; set; }

    /// <summary>The name of the file found to hold malware; null for any other kind.</summary>
    [StringLength(Attachment.MAX_NAME_LENGTH)] public string? FileName { get; set; }

    /// <summary>The name of the Expected deliverable marked Not needed; null for one that goes by its built-in kind and for any other kind of item.</summary>
    [StringLength(ExpectedDeliverableBase.MAX_NAME_LENGTH)] public string? ExpectedName { get; set; }

    /// <summary>What the Expected deliverable marked Not needed carries when it goes by its built-in kind; null for any other.</summary>
    public DeliverableCarries? ExpectedCarries { get; set; }

    /// <summary>What the Expected deliverables that were missing when the task was completed, or are again after malware was found in their file, go by; null for none and for any other kind.</summary>
    public IReadOnlyList<ExpectedDeliverableName>? MissingExpected { get; set; }

    /// <summary>How many items Asana did not share with a finished crawl or Hasana did not download; null when there are none and for any other kind.</summary>
    public int? RefusedItems { get; set; }

    /// <summary>How many rows of the Asana project mapping await the recipient; null for any other kind.</summary>
    public int? MappingRows { get; set; }

    /// <summary>The id of the Asana project whose row was sent back; null for any other kind.</summary>
    public long? AsanaProjectId { get; set; }

    /// <summary>The id of the project the recipient was named owner or added a member of, was given access to, whose description mentions the recipient, or whose Form or Rule the notice is about; null for any other kind.</summary>
    public long? ProjectId { get; set; }

    /// <summary>The id of the Form that took its last Outside request for the day, or that the Outside request the item tells of came through; null for any other and once the Form is gone.</summary>
    public long? FormId { get; set; }

    /// <summary>The id of the portfolio the recipient was added a member of or given access to; null for any other kind.</summary>
    public long? PortfolioId { get; set; }

    /// <summary>The id of the goal the recipient was named owner of, added a member of or given access to, whose description or Status update mentions the recipient, that was closed or reopened, or that owes a Status update or whose Goal period is ending; null for any other kind.</summary>
    public long? GoalId { get; set; }

    /// <summary>The result the goal was closed with; null for any other kind.</summary>
    public GoalStatus? GoalResult { get; set; }

    /// <summary>The name of the goal that was deleted; null for any other kind.</summary>
    [StringLength(DisplayName.MAX_LENGTH)] public string? GoalName { get; set; }

    /// <summary>The id of the Daily check that could not run, which may be deleted since; null for any other kind.</summary>
    public long? DailyCheckId { get; set; }

    /// <summary>The name of the channel of the Daily check that could not run; null for any other kind.</summary>
    [StringLength(DailyCheck.MAX_CHANNEL_NAME_LENGTH)] public string? DailyCheckChannel { get; set; }

    /// <summary>The id of the Access request the item is about; null for any other kind.</summary>
    public long? AccessRequestId { get; set; }

    /// <summary>The id of the attachment that is the Wizard round the item is about; null for any other kind.</summary>
    public long? WizardRoundId { get; set; }

    /// <summary>The id of the project template whose description, or the description of a task of whose Task template, was replaced; null for any other kind.</summary>
    public long? ProjectTemplateId { get; set; }

    /// <summary>The id of the Task template the description of a task of which was replaced; null for any other kind.</summary>
    public long? TaskTemplateId { get; set; }

    /// <summary>The id of the change that replaced the recipient's words; null for any other kind.</summary>
    public long? ReplacedDescriptionId { get; set; }

    /// <summary>The id of the item in the Inbox that tells the recipient of the same change and task and asks as much or more; null for an item in the Inbox itself.</summary>
    public long? InFrontId { get; set; }

    /// <summary>What the item has in common with those it can form an Inbox group with, as <see cref="InboxGroupKey" /> writes it; null for one that stands alone.</summary>
    [StringLength(InboxGroupKey.MAX_LENGTH)] public string? GroupKey { get; private set; }

    /// <summary>Which of the recipient's Inbox groups with the same <see cref="GroupKey" /> the item is in, counting from 0.</summary>
    public int GroupNumber { get; private set; }

    /// <summary>Whether the item was put away with its Inbox group, which then takes no new arrivals.</summary>
    public bool IsGroupClosed { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When the recipient saw the item, or a change dealt with what it is about; null while it is new.</summary>
    public DateTimeOffset? SeenAt { get; set; }

    /// <summary>Until when the item is put away; null for an item that is not snoozed.</summary>
    public DateTimeOffset? SnoozedUntil { get; set; }

    /// <summary>When the recipient archived the item; null while it stands.</summary>
    public DateTimeOffset? ArchivedAt { get; set; }

    public Person Recipient { get; set; } = null!;

    public Person? Actor { get; set; }

    public Rule? Rule { get; set; }

    public TaskItem? Task { get; set; }

    public AgentConnection? AgentConnection { get; set; }

    public Comment? Comment { get; set; }

    /// <summary>The comment on a Status update the item is about, whose deletion for good takes the item with it.</summary>
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public StatusUpdateComment? StatusUpdateComment { get; set; }

    /// <summary>The verdict the item is about, whose deletion takes the item with it.</summary>
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public ReviewVerdict? Verdict { get; set; }

    public Team? Team { get; set; }

    public Person? GivenTo { get; set; }

    public AsanaProject? AsanaProject { get; set; }

    public Project? Project { get; set; }

    /// <summary>The Form the notice names, whose purge leaves the item without it.</summary>
    [DeleteBehavior(DeleteBehavior.SetNull)]
    public Form? Form { get; set; }

    /// <summary>The portfolio the notice is about, whose deletion takes the item with it.</summary>
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public Portfolio? Portfolio { get; set; }

    /// <summary>The goal the notice is about, whose deletion takes the item with it.</summary>
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public Goal? Goal { get; set; }

    /// <summary>The Access request the notice is about, whose deletion takes the item with it.</summary>
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public AccessRequest? AccessRequest { get; set; }

    /// <summary>The Wizard round the notice is about, whose deletion takes the item with it.</summary>
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public TaskWizardRound? WizardRound { get; set; }

    /// <summary>The project template the notice is about, whose deletion for good takes the item with it.</summary>
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public ProjectTemplate? ProjectTemplate { get; set; }

    /// <summary>The Task template the notice is about, whose deletion for good takes the item with it.</summary>
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public TaskTemplate? TaskTemplate { get; set; }

    /// <summary>The change that replaced the recipient's words, which takes the item with it once it is undone.</summary>
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public ReplacedDescription? ReplacedDescription { get; set; }

    /// <summary>The item in the Inbox this one is kept behind, whose deletion takes this one with it.</summary>
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public InboxItem? InFront { get; set; }

    /// <summary>The Review rounds the item is about.</summary>
    public List<InboxItemReviewRound> ReviewRounds { get; set; } = new();

    /// <summary>The Decision rounds the item is about.</summary>
    public List<InboxItemDecisionRound> DecisionRounds { get; set; } = new();

    /// <summary>Whether the words of the decider mention the recipient or their team, rather than the context of the Decision request; false for an item about anything else.</summary>
    public bool IsMentionedInAnswer { get; set; }

    /// <summary>What the recipient chooses for a Notice channel to send it by.</summary>
    public NoticeTopic Topic
    {
        get
        {
            if (NoticeFacts.Of(Kind).IsMention)
                return NoticeTopic.Mentions;

            if (Kind == NoticeKind.TaskCommented)
                return NoticeTopic.Comments;

            return Queue switch
            {
                InboxQueue.AssignedToMe => NoticeTopic.AssignedToMe,
                InboxQueue.TeamIntake => NoticeTopic.TeamIntake,
                InboxQueue.ReviewsForMe => NoticeTopic.ReviewsForMe,
                InboxQueue.WaitingOnOthers => NoticeTopic.WaitingOnOthers,
                InboxQueue.Activity => NoticeTopic.RestOfActivity,
                _ => throw new InvalidOperationException($"No notice topic for the queue {Queue}."),
            };
        }
    }

    /// <summary>What a person wrote in the comment or with the verdict the item tells of, which must be loaded; null when it tells of neither.</summary>
    public string? Said => Comment?.Body ?? StatusUpdateComment?.Body ?? Verdict?.Comment;

    /// <summary>Whether the recipient has not seen the item and no change has dealt with what it is about, since it was last told or came back.</summary>
    public bool IsNew => SeenAt is null;

    /// <summary>The text of the task that holds the mention, which <see cref="DecisionRounds" /> must be loaded for; null for an item about anything else.</summary>
    public MentionPlace? MentionPlace => this switch
    {
        { Kind: not (NoticeKind.MentionedYou or NoticeKind.MentionedYourTeam) } => null,
        { CommentId: not null } => Inbox.MentionPlace.Comment,
        { VerdictId: not null } => Inbox.MentionPlace.Verdict,
        { DecisionRounds.Count: > 0 } => Inbox.MentionPlace.Decision,
        _ => Inbox.MentionPlace.Description,
    };

    /// <summary>The item that records <paramref name="notice" /> in the Inbox of the person with <paramref name="recipientId" />.</summary>
    public static InboxItem Of(Notice notice, long recipientId)
    {
        InboxItem item = new() { RecipientId = recipientId };
        item.Tell(notice);
        return item;
    }

    /// <summary>The item that keeps <paramref name="notice" /> behind <paramref name="inFront" />, for the same recipient.</summary>
    public static InboxItem Behind(InboxItem inFront, Notice notice)
    {
        InboxItem behind = Of(notice, inFront.RecipientId);
        behind.InFront = inFront;
        return behind;
    }

    /// <summary>An item that keeps what <paramref name="item" />, saved before, tells of a task now behind it.</summary>
    public static InboxItem CopyBehind(InboxItem item)
    {
        InboxItem behind = new() { InFront = item, RecipientId = item.RecipientId };
        behind.ChangeTo(item);
        return behind;
    }

    /// <summary>The queue a notice of <paramref name="kind" /> lands in for a recipient with <paramref name="stake" /> in its task.</summary>
    public static InboxQueue QueueOf(NoticeKind kind, NoticeStake stake)
    {
        NoticeFacts facts = NoticeFacts.Of(kind);
        return (stake & facts.WaitingStakes) != NoticeStake.None ? InboxQueue.WaitingOnOthers : facts.Queue;
    }

    /// <summary>Makes the item tell <paramref name="notice" /> instead, new again and back in its queue; one of a comment joins the unread comments it told of before.</summary>
    public void ChangeTo(Notice notice)
    {
        bool isJoining = IsNew && Kind == NoticeKind.TaskCommented && notice.Kind == NoticeKind.TaskCommented;
        long[] unread = isJoining ? ToldCommentIds() : [];
        Tell(notice);
        OtherCommentIds = unread;
        Renew(notice.At);
    }

    /// <summary>Makes the item tell what <paramref name="other" />, saved before, tells the same recipient of a task, seen, snoozed or archived as that one is, in no Inbox group.</summary>
    public void ChangeTo(InboxItem other)
    {
        LeaveGroup();
        Queue = other.Queue;
        Kind = other.Kind;
        ActorId = other.ActorId;
        ActorKind = other.ActorKind;
        RuleId = other.RuleId;
        TaskId = other.TaskId;
        CommentId = other.CommentId;
        OtherCommentIds = other.OtherCommentIds;
        VerdictId = other.VerdictId;
        TeamId = other.TeamId;
        GivenToId = other.GivenToId;
        DueDateMove = other.DueDateMove;
        FileName = other.FileName;
        ExpectedName = other.ExpectedName;
        ExpectedCarries = other.ExpectedCarries;
        MissingExpected = other.MissingExpected;
        ProjectId = other.ProjectId;
        FormId = other.FormId;
        ReviewRounds = other.ReviewRounds.Select(link => new InboxItemReviewRound { ReviewRoundId = link.ReviewRoundId }).ToList();
        DecisionRounds = other.DecisionRounds.Select(link => new InboxItemDecisionRound { DecisionRoundId = link.DecisionRoundId }).ToList();
        IsMentionedInAnswer = other.IsMentionedInAnswer;
        CreatedAt = other.CreatedAt;
        SeenAt = other.SeenAt;
        SnoozedUntil = other.SnoozedUntil;
        ArchivedAt = other.ArchivedAt;
    }

    /// <summary>The ids of every comment the item joins, the one it tells of among them.</summary>
    public long[] ToldCommentIds() => CommentId is { } id ? [.. OtherCommentIds, id] : OtherCommentIds;

    /// <summary>Makes the item tell of <paramref name="comment" />, one of those it joins, seen, snoozed or archived as it is.</summary>
    public void TellOf(Comment comment)
    {
        OtherCommentIds = ToldCommentIds().Where(id => id != comment.Id).ToArray();
        CommentId = comment.Id;
        ActorId = comment.AuthorId;
        ActorKind = comment.AuthorKind;
        CreatedAt = comment.CreatedAt;
    }

    /// <summary>Puts the item in the recipient's Inbox group of <paramref name="key" /> with <paramref name="number" />.</summary>
    public void JoinGroup(InboxGroupKey key, int number)
    {
        GroupKey = key.ToString();
        GroupNumber = number;
        IsGroupClosed = false;
    }

    /// <summary>Takes the item out of its Inbox group for good.</summary>
    public void LeaveGroup()
    {
        GroupKey = null;
        GroupNumber = 0;
        IsGroupClosed = false;
    }

    /// <summary>Moves the item from its Inbox group, if it is in one, to the one with <paramref name="number" /> and the same key, which takes no new arrivals on the item's account.</summary>
    public void MoveToClosedGroup(int number)
    {
        if (GroupKey is null)
            return;

        GroupNumber = number;
        IsGroupClosed = true;
    }

    /// <summary>Whether the item was not told anew, put away, put back or moved to another Inbox group since it was read as <paramref name="earlier" />.</summary>
    public bool StandsAs(InboxItem earlier) =>
        CreatedAt == earlier.CreatedAt && ArchivedAt == earlier.ArchivedAt && SnoozedUntil == earlier.SnoozedUntil && GroupKey == earlier.GroupKey && GroupNumber == earlier.GroupNumber;

    /// <summary>Makes the item no longer new as of <paramref name="now" />, seen by the recipient or dealt with by a change.</summary>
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

    /// <summary>Makes the item new again as of <paramref name="now" />, back in its queue unless it is still snoozed then.</summary>
    public void RenewUnlessSnoozed(DateTimeOffset now)
    {
        if (!IsSnoozedAt(now))
        {
            Renew(now);
            return;
        }

        CreatedAt = now;
        SeenAt = null;
    }

    /// <summary>Whether the item stands put away by a snooze that lasts past <paramref name="now" />.</summary>
    public bool IsSnoozedAt(DateTimeOffset now) => IS_SNOOZED(this, now);

    /// <summary>The items put away by a snooze that lasts past <paramref name="now" />.</summary>
    public static Expression<Func<InboxItem, bool>> SnoozedAt(DateTimeOffset now) => SNOOZED.With(now);

    /// <summary>Puts a snoozed or archived item back in its queue.</summary>
    public void Restore()
    {
        SnoozedUntil = null;
        ArchivedAt = null;
    }

    private void Tell(Notice notice)
    {
        LeaveGroup();
        Queue = QueueOf(notice.Kind, notice.StakeOf(RecipientId));
        Kind = notice.Kind;
        ActorId = notice.ActorId;
        ActorKind = notice.ActorKind;
        RuleId = notice.RuleId;
        TaskId = notice.TaskId;
        AgentConnection = notice.AgentConnection is { Id: 0 } connected ? connected : null;
        AgentConnectionId = notice.AgentConnection is { Id: not 0 } known ? known.Id : null;
        Comment = notice.Comment is { Id: 0 } written ? written : null;
        CommentId = notice.Comment is { Id: not 0 } saved ? saved.Id : null;
        OtherCommentIds = [];
        StatusUpdateComment = notice.StatusUpdateComment is { Id: 0 } added ? added : null;
        StatusUpdateCommentId = notice.StatusUpdateComment is { Id: not 0 } kept ? kept.Id : null;
        Verdict = notice.Verdict is { Id: 0 } given ? given : null;
        VerdictId = notice.Verdict is { Id: not 0 } stored ? stored.Id : null;
        TeamId = notice.TeamId;
        GivenToId = notice.GivenToId;
        DueDateMove = notice.DueDateMove;
        FileName = notice.FileName;
        ExpectedName = notice.Expected?.Name;
        ExpectedCarries = notice.Expected?.Carries;
        MissingExpected = notice.MissingExpected.Count > 0 ? notice.MissingExpected : null;
        RefusedItems = notice.RefusedItems;
        MappingRows = notice.MappingRows;
        AsanaProjectId = notice.AsanaProjectId;
        ProjectId = notice.ProjectId;
        FormId = notice.FormId;
        PortfolioId = notice.PortfolioId;
        GoalId = notice.GoalId;
        GoalResult = notice.GoalResult;
        GoalName = notice.GoalName;
        DailyCheckId = notice.DailyCheck?.Id;
        DailyCheckChannel = notice.DailyCheck?.ChannelName;
        AccessRequestId = notice.AccessRequestId;
        WizardRoundId = notice.WizardRoundId;
        ProjectTemplateId = notice.ProjectTemplateId;
        TaskTemplateId = notice.TaskTemplateId;
        ReplacedDescription = notice.ReplacedDescription;
        ReviewRounds = notice.ReviewRounds.Select(LinkOf).ToList();
        DecisionRounds = notice.DecisionRounds.Select(LinkOf).ToList();
        IsMentionedInAnswer = notice.IsMentionedInAnswer;
        CreatedAt = notice.At;
    }

    private static InboxItemReviewRound LinkOf(ReviewRound round) =>
        round.Id == 0 ? new InboxItemReviewRound { ReviewRound = round } : new InboxItemReviewRound { ReviewRoundId = round.Id };

    private static InboxItemDecisionRound LinkOf(DecisionRound round) =>
        round.Id == 0 ? new InboxItemDecisionRound { DecisionRound = round } : new InboxItemDecisionRound { DecisionRoundId = round.Id };

    private static TimeSpan DurationOf(SnoozePeriod period) => period switch
    {
        SnoozePeriod.ThreeHours => THREE_HOURS,
        SnoozePeriod.OneDay => ONE_DAY,
        SnoozePeriod.OneWeek => ONE_WEEK,
        _ => throw new ArgumentOutOfRangeException(nameof(period)),
    };
}
