using System.Collections.Frozen;
using Hasana.Domain.Activity;

namespace Hasana.Domain.Inbox;

/// <summary>
///     What is true of every notice of one kind: its queue, the place an item about no task opens, the stakes that put it in <see cref="InboxQueue.WaitingOnOthers" /> instead, what it is about, whose answer it waits for, what it weighs in
///     Activity, which is the least it weighs in any queue, whether it tells of a mention, whether it tells that words of the recipient were replaced, whether alike ones fold into an Inbox group, whether it gives way to none,
///     the change whose given reason it tells if any and whether it tells of an answer to a Decision request.
/// </summary>
public sealed record NoticeFacts(InboxQueue Queue, InboxPlace Opens, NoticeStake WaitingStakes = NoticeStake.None, InboxSubject Subject = InboxSubject.None, InboxAnswerer Answerer = InboxAnswerer.Nobody, NoticeWeight LeastWeight = NoticeWeight.Other, bool IsMention = false, bool IsReplacedText = false, bool CanGroup = false, bool ShouldStandAlone = false, ActivityKind? Reason = null, bool IsDecisionAnswer = false)
{
    /// <summary>The kinds that tell of a task waiting for somebody to be assigned, whose items are taken back when it leaves within the change that brought it.</summary>
    public static readonly NoticeKind[] ARRIVALS = [NoticeKind.LandedInIntake, NoticeKind.ReturnedToIntake, NoticeKind.FormTaskUnassigned];

    private static readonly FrozenDictionary<NoticeKind, NoticeFacts> FACTS = new Dictionary<NoticeKind, NoticeFacts>
    {
        { NoticeKind.Assigned, new NoticeFacts(InboxQueue.AssignedToMe, InboxPlace.Nothing, Subject: InboxSubject.Assignment, Answerer: InboxAnswerer.Reader, CanGroup: true) },
        { NoticeKind.MentionedYou, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, LeastWeight: NoticeWeight.Mention, IsMention: true) },
        { NoticeKind.MentionedYourTeam, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, LeastWeight: NoticeWeight.TeamMention, IsMention: true) },
        { NoticeKind.LandedInIntake, new NoticeFacts(InboxQueue.TeamIntake, InboxPlace.Nothing, Subject: InboxSubject.Intake, Answerer: InboxAnswerer.Team, CanGroup: true) },
        { NoticeKind.ReviewRequested, new NoticeFacts(InboxQueue.ReviewsForMe, InboxPlace.Nothing, Subject: InboxSubject.Review, Answerer: InboxAnswerer.Reader) },
        { NoticeKind.ReviewApproved, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester | NoticeStake.Assignee, CanGroup: true) },
        { NoticeKind.ReviewChangesRequested, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester | NoticeStake.Assignee) },
        { NoticeKind.ReviewRejected, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester | NoticeStake.Assignee) },
        { NoticeKind.ReviewCommented, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester | NoticeStake.Assignee) },
        { NoticeKind.QuestionAsked, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester, LeastWeight: NoticeWeight.Answer) },
        { NoticeKind.Declined, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester, CanGroup: true, Reason: ActivityKind.Declined) },
        { NoticeKind.MergedAsDuplicate, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester, CanGroup: true) },
        { NoticeKind.DecisionRequested, new NoticeFacts(InboxQueue.ReviewsForMe, InboxPlace.Nothing, Subject: InboxSubject.Decision, Answerer: InboxAnswerer.Reader) },
        { NoticeKind.DecisionMade, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester | NoticeStake.Assignee, Subject: InboxSubject.Decision, IsDecisionAnswer: true) },
        { NoticeKind.DecisionRevisionAsked, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester | NoticeStake.Assignee, Subject: InboxSubject.Decision, IsDecisionAnswer: true) },
        { NoticeKind.ProposalDeclined, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester | NoticeStake.Assignee, Subject: InboxSubject.Decision, IsDecisionAnswer: true) },
        { NoticeKind.AgentConnected, new NoticeFacts(InboxQueue.Activity, InboxPlace.ConnectedAgents) },
        { NoticeKind.LeftTeam, new NoticeFacts(InboxQueue.TeamIntake, InboxPlace.Intake) },
        { NoticeKind.DueDateChanged, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester, LeastWeight: NoticeWeight.DateChange) },
        { NoticeKind.DueDatePassedRequested, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, LeastWeight: NoticeWeight.DateChange) },
        { NoticeKind.TriageTargetPassed, new NoticeFacts(InboxQueue.TeamIntake, InboxPlace.Nothing, Subject: InboxSubject.Intake, Answerer: InboxAnswerer.Team, CanGroup: true) },
        { NoticeKind.TeamReviewRequested, new NoticeFacts(InboxQueue.TeamIntake, InboxPlace.Nothing, Subject: InboxSubject.Review, Answerer: InboxAnswerer.Team) },
        { NoticeKind.TeamDecisionRequested, new NoticeFacts(InboxQueue.TeamIntake, InboxPlace.Nothing, Subject: InboxSubject.Decision, Answerer: InboxAnswerer.Team) },
        { NoticeKind.ReviewHanded, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester | NoticeStake.Assignee) },
        { NoticeKind.ReviewDeclined, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester | NoticeStake.Assignee, Subject: InboxSubject.Review, Reason: ActivityKind.ReviewDeclined) },
        { NoticeKind.AskedPersonDeactivated, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester | NoticeStake.Assignee) },
        { NoticeKind.ReviewerBecameAssignee, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester | NoticeStake.Assignee) },
        { NoticeKind.ReviewDueSoon, new NoticeFacts(InboxQueue.ReviewsForMe, InboxPlace.Nothing, Subject: InboxSubject.Review, Answerer: InboxAnswerer.Reader) },
        { NoticeKind.ReviewLate, new NoticeFacts(InboxQueue.ReviewsForMe, InboxPlace.Nothing, Subject: InboxSubject.Review, Answerer: InboxAnswerer.Reader) },
        { NoticeKind.ReviewLateForAuthor, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, Subject: InboxSubject.Review, Answerer: InboxAnswerer.Others) },
        { NoticeKind.TeamReviewDueSoon, new NoticeFacts(InboxQueue.TeamIntake, InboxPlace.Nothing, Subject: InboxSubject.Review, Answerer: InboxAnswerer.Team) },
        { NoticeKind.TeamReviewLate, new NoticeFacts(InboxQueue.TeamIntake, InboxPlace.Nothing, Subject: InboxSubject.Review, Answerer: InboxAnswerer.Team) },
        { NoticeKind.DecisionDueSoon, new NoticeFacts(InboxQueue.ReviewsForMe, InboxPlace.Nothing, Subject: InboxSubject.Decision, Answerer: InboxAnswerer.Reader) },
        { NoticeKind.DecisionLate, new NoticeFacts(InboxQueue.ReviewsForMe, InboxPlace.Nothing, Subject: InboxSubject.Decision, Answerer: InboxAnswerer.Reader) },
        { NoticeKind.DecisionLateForAuthor, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, Subject: InboxSubject.Decision, Answerer: InboxAnswerer.Others) },
        { NoticeKind.TeamDecisionDueSoon, new NoticeFacts(InboxQueue.TeamIntake, InboxPlace.Nothing, Subject: InboxSubject.Decision, Answerer: InboxAnswerer.Team) },
        { NoticeKind.TeamDecisionLate, new NoticeFacts(InboxQueue.TeamIntake, InboxPlace.Nothing, Subject: InboxSubject.Decision, Answerer: InboxAnswerer.Team) },
        { NoticeKind.WorkRejected, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester) },
        { NoticeKind.ClosedAsRejected, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester) },
        { NoticeKind.DueDateExtendedPastRequested, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester, LeastWeight: NoticeWeight.DateChange) },
        { NoticeKind.PullRequestApproved, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester | NoticeStake.Assignee) },
        { NoticeKind.PullRequestChangesRequested, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester | NoticeStake.Assignee) },
        { NoticeKind.PullRequestClosed, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester | NoticeStake.Assignee) },
        { NoticeKind.FileInfected, new NoticeFacts(InboxQueue.Activity, InboxPlace.ProjectOverview) },
        { NoticeKind.CrawlFinished, new NoticeFacts(InboxQueue.Activity, InboxPlace.Import) },
        { NoticeKind.CrawlFailed, new NoticeFacts(InboxQueue.Activity, InboxPlace.Import) },
        { NoticeKind.ImportFinished, new NoticeFacts(InboxQueue.Activity, InboxPlace.Import) },
        { NoticeKind.ImportFailed, new NoticeFacts(InboxQueue.Activity, InboxPlace.Import) },
        { NoticeKind.QuestionAnswered, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester | NoticeStake.Assignee) },
        { NoticeKind.MappingAwaitsSignOff, new NoticeFacts(InboxQueue.Activity, InboxPlace.Import) },
        { NoticeKind.MappingSentBack, new NoticeFacts(InboxQueue.Activity, InboxPlace.Import) },
        { NoticeKind.MentionedInProject, new NoticeFacts(InboxQueue.Activity, InboxPlace.ProjectOverview, IsMention: true) },
        { NoticeKind.MentionedYourTeamInProject, new NoticeFacts(InboxQueue.Activity, InboxPlace.ProjectOverview, IsMention: true) },
        { NoticeKind.BlockingTaskAdded, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, CanGroup: true) },
        { NoticeKind.NamedProjectOwner, new NoticeFacts(InboxQueue.Activity, InboxPlace.ProjectOverview) },
        { NoticeKind.AddedToProject, new NoticeFacts(InboxQueue.Activity, InboxPlace.ProjectOverview) },
        { NoticeKind.MentionedInStatusUpdate, new NoticeFacts(InboxQueue.Activity, InboxPlace.ProjectOverview, IsMention: true) },
        { NoticeKind.MentionedYourTeamInStatusUpdate, new NoticeFacts(InboxQueue.Activity, InboxPlace.ProjectOverview, IsMention: true) },
        { NoticeKind.DueDateChangeUndone, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester, LeastWeight: NoticeWeight.DateChange) },
        { NoticeKind.BlockingTaskCompleted, new NoticeFacts(InboxQueue.WaitingOnOthers, InboxPlace.Nothing, CanGroup: true) },
        { NoticeKind.LeftInConflict, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing) },
        { NoticeKind.BlockingTaskAddedInConflict, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing) },
        { NoticeKind.ImportLinksFailed, new NoticeFacts(InboxQueue.Activity, InboxPlace.Import) },
        { NoticeKind.CommentedOnStatusUpdate, new NoticeFacts(InboxQueue.Activity, InboxPlace.ProjectOverview) },
        { NoticeKind.MentionedInStatusUpdateComment, new NoticeFacts(InboxQueue.Activity, InboxPlace.ProjectOverview, IsMention: true) },
        { NoticeKind.MentionedYourTeamInStatusUpdateComment, new NoticeFacts(InboxQueue.Activity, InboxPlace.ProjectOverview, IsMention: true) },
        { NoticeKind.StatusUpdateDue, new NoticeFacts(InboxQueue.AssignedToMe, InboxPlace.ProjectOverview, Subject: InboxSubject.StatusUpdate, Answerer: InboxAnswerer.Reader) },
        { NoticeKind.StatusLate, new NoticeFacts(InboxQueue.Activity, InboxPlace.ProjectOverview, Subject: InboxSubject.StatusUpdate, Answerer: InboxAnswerer.Others) },
        { NoticeKind.OwedStatusLate, new NoticeFacts(InboxQueue.AssignedToMe, InboxPlace.ProjectOverview, Subject: InboxSubject.StatusUpdate, Answerer: InboxAnswerer.Reader) },
        { NoticeKind.MentionedInRecordedDecision, new NoticeFacts(InboxQueue.Activity, InboxPlace.ProjectDecisions, IsMention: true) },
        { NoticeKind.MentionedYourTeamInRecordedDecision, new NoticeFacts(InboxQueue.Activity, InboxPlace.ProjectDecisions, IsMention: true) },
        { NoticeKind.PastTargetFinish, new NoticeFacts(InboxQueue.Activity, InboxPlace.ProjectOverview, Subject: InboxSubject.TargetFinish, Answerer: InboxAnswerer.Others) },
        { NoticeKind.DecisionSuperseded, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, Subject: InboxSubject.Decision) },
        { NoticeKind.DecisionStandsAgain, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, Subject: InboxSubject.Decision) },
        { NoticeKind.AddedToPortfolio, new NoticeFacts(InboxQueue.Activity, InboxPlace.Portfolio) },
        { NoticeKind.MilestoneLate, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, Subject: InboxSubject.Milestone, Answerer: InboxAnswerer.Others) },
        { NoticeKind.AccessRequested, new NoticeFacts(InboxQueue.TeamIntake, InboxPlace.Nothing) },
        { NoticeKind.AccessGranted, new NoticeFacts(InboxQueue.Activity, InboxPlace.GrantedItem) },
        { NoticeKind.AccessDeclined, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing) },
        { NoticeKind.NamedGoalOwner, new NoticeFacts(InboxQueue.Activity, InboxPlace.Goal) },
        { NoticeKind.MentionedInGoal, new NoticeFacts(InboxQueue.Activity, InboxPlace.Goal, IsMention: true) },
        { NoticeKind.MentionedYourTeamInGoal, new NoticeFacts(InboxQueue.Activity, InboxPlace.Goal, IsMention: true) },
        { NoticeKind.AddedToGoal, new NoticeFacts(InboxQueue.Activity, InboxPlace.Goal) },
        { NoticeKind.GoalClosed, new NoticeFacts(InboxQueue.Activity, InboxPlace.Goal) },
        { NoticeKind.GoalReopened, new NoticeFacts(InboxQueue.Activity, InboxPlace.Goal) },
        { NoticeKind.GoalDeleted, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing) },
        { NoticeKind.MentionedInGoalStatusUpdate, new NoticeFacts(InboxQueue.Activity, InboxPlace.Goal, IsMention: true) },
        { NoticeKind.MentionedYourTeamInGoalStatusUpdate, new NoticeFacts(InboxQueue.Activity, InboxPlace.Goal, IsMention: true) },
        { NoticeKind.FormTaskUnassigned, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, LeastWeight: NoticeWeight.Intake, CanGroup: true) },
        { NoticeKind.WizardRoundAsked, new NoticeFacts(InboxQueue.ReviewsForMe, InboxPlace.Nothing, Subject: InboxSubject.WizardRound, Answerer: InboxAnswerer.Reader) },
        { NoticeKind.WizardRoundFinished, new NoticeFacts(InboxQueue.WaitingOnOthers, InboxPlace.Nothing, Subject: InboxSubject.WizardRound) },
        { NoticeKind.FormFullToday, new NoticeFacts(InboxQueue.TeamIntake, InboxPlace.ProjectForms) },
        { NoticeKind.TurnstileRefused, new NoticeFacts(InboxQueue.Activity, InboxPlace.OrganisationSettings) },
        { NoticeKind.RuleSkipsAction, new NoticeFacts(InboxQueue.Activity, InboxPlace.Rule, Subject: InboxSubject.Rule) },
        { NoticeKind.RuleStopped, new NoticeFacts(InboxQueue.Activity, InboxPlace.Rule, Subject: InboxSubject.Rule) },
        { NoticeKind.GoalStatusUpdateDue, new NoticeFacts(InboxQueue.AssignedToMe, InboxPlace.Goal, Subject: InboxSubject.GoalReminder, Answerer: InboxAnswerer.Reader) },
        { NoticeKind.GoalPeriodEnding, new NoticeFacts(InboxQueue.AssignedToMe, InboxPlace.Goal, Subject: InboxSubject.GoalReminder, Answerer: InboxAnswerer.Reader) },
        { NoticeKind.GoalPeriodEndingWithUpdateDue, new NoticeFacts(InboxQueue.AssignedToMe, InboxPlace.Goal, Subject: InboxSubject.GoalReminder, Answerer: InboxAnswerer.Reader) },
        { NoticeKind.SlackRefused, new NoticeFacts(InboxQueue.Activity, InboxPlace.SlackSettings) },
        { NoticeKind.SlackLinkRefused, new NoticeFacts(InboxQueue.Activity, InboxPlace.NoticeChannels) },
        { NoticeKind.Appreciated, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing) },
        { NoticeKind.DescriptionReplaced, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, IsReplacedText: true, ShouldStandAlone: true) },
        { NoticeKind.ProjectDescriptionReplaced, new NoticeFacts(InboxQueue.Activity, InboxPlace.ProjectOverview, IsReplacedText: true) },
        { NoticeKind.GoalDescriptionReplaced, new NoticeFacts(InboxQueue.Activity, InboxPlace.Goal, IsReplacedText: true) },
        { NoticeKind.TemplateDescriptionReplaced, new NoticeFacts(InboxQueue.Activity, InboxPlace.Template, IsReplacedText: true) },
        { NoticeKind.TaskCommented, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, LeastWeight: NoticeWeight.Comment) },
        { NoticeKind.TaskCompleted, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester, CanGroup: true) },
        { NoticeKind.TaskGivenAway, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, CanGroup: true) },
        { NoticeKind.RequestAssigned, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester, Subject: InboxSubject.Request, CanGroup: true) },
        { NoticeKind.TaskDue, new NoticeFacts(InboxQueue.AssignedToMe, InboxPlace.Nothing, Subject: InboxSubject.DueDate, Answerer: InboxAnswerer.Reader) },
        { NoticeKind.TaskLate, new NoticeFacts(InboxQueue.AssignedToMe, InboxPlace.Nothing, Subject: InboxSubject.DueDate, Answerer: InboxAnswerer.Reader) },
        { NoticeKind.ReviewFilesChanged, new NoticeFacts(InboxQueue.ReviewsForMe, InboxPlace.Nothing, Subject: InboxSubject.Review, Answerer: InboxAnswerer.Reader) },
        { NoticeKind.ReturnedToIntake, new NoticeFacts(InboxQueue.TeamIntake, InboxPlace.Nothing, Subject: InboxSubject.Intake, Answerer: InboxAnswerer.Team, Reason: ActivityKind.ReturnedToIntake) },
        { NoticeKind.DailyCheckBroken, new NoticeFacts(InboxQueue.Activity, InboxPlace.DailyCheck, Subject: InboxSubject.DailyCheck) },
        { NoticeKind.ExpectedDeliverablesChanged, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing) },
        { NoticeKind.ExpectedDeliverablesHandedOver, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester) },
        { NoticeKind.ExpectedDeliverableNotNeeded, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing, WaitingStakes: NoticeStake.Requester, Reason: ActivityKind.ExpectedDeliverableNotNeeded) },
        { NoticeKind.ExpectedFileInfected, new NoticeFacts(InboxQueue.Activity, InboxPlace.Nothing) },
    }.ToFrozenDictionary();

    /// <summary>Whether the kind tells that a task's Due date moved.</summary>
    public bool IsDueDateMove => LeastWeight == NoticeWeight.DateChange;

    /// <summary>Whether the kind asks the recipient for their own verdict, decision or Wizard round answers.</summary>
    public bool IsAskingForAnswer => this is { Answerer: InboxAnswerer.Reader, Subject: InboxSubject.Review or InboxSubject.Decision or InboxSubject.WizardRound };

    /// <summary>The facts of <paramref name="kind" />.</summary>
    public static NoticeFacts Of(NoticeKind kind) => FACTS[kind];

    /// <summary>How much a notice of <paramref name="kind" /> that lands in <paramref name="queue" /> asks of its recipient.</summary>
    public static NoticeWeight WeightOf(NoticeKind kind, InboxQueue queue)
    {
        NoticeWeight inQueue = queue switch
        {
            InboxQueue.ReviewsForMe => NoticeWeight.Answer,
            InboxQueue.AssignedToMe => NoticeWeight.Assignment,
            InboxQueue.TeamIntake => NoticeWeight.Intake,
            InboxQueue.WaitingOnOthers => NoticeWeight.Awaited,
            _ => NoticeWeight.Other,
        };
        NoticeWeight least = Of(kind).LeastWeight;
        return inQueue switch
        {
            NoticeWeight.Other => least,
            NoticeWeight.Awaited when least == NoticeWeight.DateChange => NoticeWeight.AwaitedDate,
            _ => least < inQueue ? least : inQueue,
        };
    }
}
