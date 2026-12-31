using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;

namespace Hasana.Domain.Tests;

public sealed class NoticeFactsTests
{
    public static readonly TheoryData<NoticeKind, InboxQueue, NoticeStake, InboxSubject, InboxAnswerer, InboxPlace> KINDS = new()
    {
        { NoticeKind.Assigned, InboxQueue.AssignedToMe, NoticeStake.None, InboxSubject.Assignment, InboxAnswerer.Reader, InboxPlace.Nothing },
        { NoticeKind.Appreciated, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.MentionedYou, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.MentionedYourTeam, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.LandedInIntake, InboxQueue.TeamIntake, NoticeStake.None, InboxSubject.Intake, InboxAnswerer.Team, InboxPlace.Nothing },
        { NoticeKind.ReviewRequested, InboxQueue.ReviewsForMe, NoticeStake.None, InboxSubject.Review, InboxAnswerer.Reader, InboxPlace.Nothing },
        { NoticeKind.ReviewApproved, InboxQueue.Activity, NoticeStake.Requester | NoticeStake.Assignee, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.ReviewChangesRequested, InboxQueue.Activity, NoticeStake.Requester | NoticeStake.Assignee, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.ReviewRejected, InboxQueue.Activity, NoticeStake.Requester | NoticeStake.Assignee, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.ReviewCommented, InboxQueue.Activity, NoticeStake.Requester | NoticeStake.Assignee, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.QuestionAsked, InboxQueue.Activity, NoticeStake.Requester, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.Declined, InboxQueue.Activity, NoticeStake.Requester, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.MergedAsDuplicate, InboxQueue.Activity, NoticeStake.Requester, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.DecisionRequested, InboxQueue.ReviewsForMe, NoticeStake.None, InboxSubject.Decision, InboxAnswerer.Reader, InboxPlace.Nothing },
        { NoticeKind.DecisionMade, InboxQueue.Activity, NoticeStake.Requester | NoticeStake.Assignee, InboxSubject.Decision, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.DecisionRevisionAsked, InboxQueue.Activity, NoticeStake.Requester | NoticeStake.Assignee, InboxSubject.Decision, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.ProposalDeclined, InboxQueue.Activity, NoticeStake.Requester | NoticeStake.Assignee, InboxSubject.Decision, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.AgentConnected, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.ConnectedAgents },
        { NoticeKind.LeftTeam, InboxQueue.TeamIntake, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Intake },
        { NoticeKind.DueDateChanged, InboxQueue.Activity, NoticeStake.Requester, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.DueDatePassedRequested, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.TriageTargetPassed, InboxQueue.TeamIntake, NoticeStake.None, InboxSubject.Intake, InboxAnswerer.Team, InboxPlace.Nothing },
        { NoticeKind.TeamReviewRequested, InboxQueue.TeamIntake, NoticeStake.None, InboxSubject.Review, InboxAnswerer.Team, InboxPlace.Nothing },
        { NoticeKind.TeamDecisionRequested, InboxQueue.TeamIntake, NoticeStake.None, InboxSubject.Decision, InboxAnswerer.Team, InboxPlace.Nothing },
        { NoticeKind.ReviewHanded, InboxQueue.Activity, NoticeStake.Requester | NoticeStake.Assignee, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.ReviewDeclined, InboxQueue.Activity, NoticeStake.Requester | NoticeStake.Assignee, InboxSubject.Review, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.ReviewDueSoon, InboxQueue.ReviewsForMe, NoticeStake.None, InboxSubject.Review, InboxAnswerer.Reader, InboxPlace.Nothing },
        { NoticeKind.ReviewLate, InboxQueue.ReviewsForMe, NoticeStake.None, InboxSubject.Review, InboxAnswerer.Reader, InboxPlace.Nothing },
        { NoticeKind.ReviewLateForAuthor, InboxQueue.Activity, NoticeStake.None, InboxSubject.Review, InboxAnswerer.Others, InboxPlace.Nothing },
        { NoticeKind.TeamReviewDueSoon, InboxQueue.TeamIntake, NoticeStake.None, InboxSubject.Review, InboxAnswerer.Team, InboxPlace.Nothing },
        { NoticeKind.TeamReviewLate, InboxQueue.TeamIntake, NoticeStake.None, InboxSubject.Review, InboxAnswerer.Team, InboxPlace.Nothing },
        { NoticeKind.DecisionDueSoon, InboxQueue.ReviewsForMe, NoticeStake.None, InboxSubject.Decision, InboxAnswerer.Reader, InboxPlace.Nothing },
        { NoticeKind.DecisionLate, InboxQueue.ReviewsForMe, NoticeStake.None, InboxSubject.Decision, InboxAnswerer.Reader, InboxPlace.Nothing },
        { NoticeKind.DecisionLateForAuthor, InboxQueue.Activity, NoticeStake.None, InboxSubject.Decision, InboxAnswerer.Others, InboxPlace.Nothing },
        { NoticeKind.TeamDecisionDueSoon, InboxQueue.TeamIntake, NoticeStake.None, InboxSubject.Decision, InboxAnswerer.Team, InboxPlace.Nothing },
        { NoticeKind.TeamDecisionLate, InboxQueue.TeamIntake, NoticeStake.None, InboxSubject.Decision, InboxAnswerer.Team, InboxPlace.Nothing },
        { NoticeKind.WorkRejected, InboxQueue.Activity, NoticeStake.Requester, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.ClosedAsRejected, InboxQueue.Activity, NoticeStake.Requester, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.DueDateExtendedPastRequested, InboxQueue.Activity, NoticeStake.Requester, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.PullRequestApproved, InboxQueue.Activity, NoticeStake.Requester | NoticeStake.Assignee, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.PullRequestChangesRequested, InboxQueue.Activity, NoticeStake.Requester | NoticeStake.Assignee, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.PullRequestClosed, InboxQueue.Activity, NoticeStake.Requester | NoticeStake.Assignee, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.FileInfected, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.ProjectOverview },
        { NoticeKind.CrawlFinished, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Import },
        { NoticeKind.CrawlFailed, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Import },
        { NoticeKind.ImportFinished, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Import },
        { NoticeKind.ImportFailed, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Import },
        { NoticeKind.QuestionAnswered, InboxQueue.Activity, NoticeStake.Requester | NoticeStake.Assignee, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.MappingAwaitsSignOff, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Import },
        { NoticeKind.MappingSentBack, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Import },
        { NoticeKind.MentionedInProject, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.ProjectOverview },
        { NoticeKind.MentionedYourTeamInProject, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.ProjectOverview },
        { NoticeKind.BlockingTaskAdded, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.NamedProjectOwner, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.ProjectOverview },
        { NoticeKind.AddedToProject, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.ProjectOverview },
        { NoticeKind.MentionedInStatusUpdate, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.ProjectOverview },
        { NoticeKind.MentionedYourTeamInStatusUpdate, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.ProjectOverview },
        { NoticeKind.DueDateChangeUndone, InboxQueue.Activity, NoticeStake.Requester, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.BlockingTaskCompleted, InboxQueue.WaitingOnOthers, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.LeftInConflict, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.BlockingTaskAddedInConflict, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.ImportLinksFailed, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Import },
        { NoticeKind.CommentedOnStatusUpdate, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.ProjectOverview },
        { NoticeKind.MentionedInStatusUpdateComment, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.ProjectOverview },
        { NoticeKind.MentionedYourTeamInStatusUpdateComment, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.ProjectOverview },
        { NoticeKind.StatusUpdateDue, InboxQueue.AssignedToMe, NoticeStake.None, InboxSubject.StatusUpdate, InboxAnswerer.Reader, InboxPlace.ProjectOverview },
        { NoticeKind.StatusLate, InboxQueue.Activity, NoticeStake.None, InboxSubject.StatusUpdate, InboxAnswerer.Others, InboxPlace.ProjectOverview },
        { NoticeKind.AskedPersonDeactivated, InboxQueue.Activity, NoticeStake.Requester | NoticeStake.Assignee, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.ReviewerBecameAssignee, InboxQueue.Activity, NoticeStake.Requester | NoticeStake.Assignee, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.OwedStatusLate, InboxQueue.AssignedToMe, NoticeStake.None, InboxSubject.StatusUpdate, InboxAnswerer.Reader, InboxPlace.ProjectOverview },
        { NoticeKind.MentionedInRecordedDecision, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.ProjectDecisions },
        { NoticeKind.MentionedYourTeamInRecordedDecision, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.ProjectDecisions },
        { NoticeKind.PastTargetFinish, InboxQueue.Activity, NoticeStake.None, InboxSubject.TargetFinish, InboxAnswerer.Others, InboxPlace.ProjectOverview },
        { NoticeKind.DecisionSuperseded, InboxQueue.Activity, NoticeStake.None, InboxSubject.Decision, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.DecisionStandsAgain, InboxQueue.Activity, NoticeStake.None, InboxSubject.Decision, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.AddedToPortfolio, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Portfolio },
        { NoticeKind.MilestoneLate, InboxQueue.Activity, NoticeStake.None, InboxSubject.Milestone, InboxAnswerer.Others, InboxPlace.Nothing },
        { NoticeKind.AccessRequested, InboxQueue.TeamIntake, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.NamedGoalOwner, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Goal },
        { NoticeKind.MentionedInGoal, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Goal },
        { NoticeKind.MentionedYourTeamInGoal, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Goal },
        { NoticeKind.AddedToGoal, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Goal },
        { NoticeKind.GoalClosed, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Goal },
        { NoticeKind.GoalReopened, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Goal },
        { NoticeKind.GoalStatusUpdateDue, InboxQueue.AssignedToMe, NoticeStake.None, InboxSubject.GoalReminder, InboxAnswerer.Reader, InboxPlace.Goal },
        { NoticeKind.GoalPeriodEnding, InboxQueue.AssignedToMe, NoticeStake.None, InboxSubject.GoalReminder, InboxAnswerer.Reader, InboxPlace.Goal },
        { NoticeKind.GoalPeriodEndingWithUpdateDue, InboxQueue.AssignedToMe, NoticeStake.None, InboxSubject.GoalReminder, InboxAnswerer.Reader, InboxPlace.Goal },
        { NoticeKind.GoalDeleted, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.MentionedInGoalStatusUpdate, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Goal },
        { NoticeKind.MentionedYourTeamInGoalStatusUpdate, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Goal },
        { NoticeKind.AccessGranted, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.GrantedItem },
        { NoticeKind.AccessDeclined, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.FormTaskUnassigned, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.WizardRoundAsked, InboxQueue.ReviewsForMe, NoticeStake.None, InboxSubject.WizardRound, InboxAnswerer.Reader, InboxPlace.Nothing },
        { NoticeKind.WizardRoundFinished, InboxQueue.WaitingOnOthers, NoticeStake.None, InboxSubject.WizardRound, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.FormFullToday, InboxQueue.TeamIntake, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.ProjectForms },
        { NoticeKind.TurnstileRefused, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.OrganisationSettings },
        { NoticeKind.RuleSkipsAction, InboxQueue.Activity, NoticeStake.None, InboxSubject.Rule, InboxAnswerer.Nobody, InboxPlace.Rule },
        { NoticeKind.RuleStopped, InboxQueue.Activity, NoticeStake.None, InboxSubject.Rule, InboxAnswerer.Nobody, InboxPlace.Rule },
        { NoticeKind.SlackRefused, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.SlackSettings },
        { NoticeKind.SlackLinkRefused, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.NoticeChannels },
        { NoticeKind.DescriptionReplaced, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.ProjectDescriptionReplaced, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.ProjectOverview },
        { NoticeKind.GoalDescriptionReplaced, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Goal },
        { NoticeKind.TemplateDescriptionReplaced, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Template },
        { NoticeKind.TaskCommented, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.TaskCompleted, InboxQueue.Activity, NoticeStake.Requester, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.TaskGivenAway, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.RequestAssigned, InboxQueue.Activity, NoticeStake.Requester, InboxSubject.Request, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.TaskDue, InboxQueue.AssignedToMe, NoticeStake.None, InboxSubject.DueDate, InboxAnswerer.Reader, InboxPlace.Nothing },
        { NoticeKind.TaskLate, InboxQueue.AssignedToMe, NoticeStake.None, InboxSubject.DueDate, InboxAnswerer.Reader, InboxPlace.Nothing },
        { NoticeKind.ExpectedDeliverablesChanged, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.ExpectedDeliverablesHandedOver, InboxQueue.Activity, NoticeStake.Requester, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.ExpectedDeliverableNotNeeded, InboxQueue.Activity, NoticeStake.Requester, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.ExpectedFileInfected, InboxQueue.Activity, NoticeStake.None, InboxSubject.None, InboxAnswerer.Nobody, InboxPlace.Nothing },
        { NoticeKind.ReviewFilesChanged, InboxQueue.ReviewsForMe, NoticeStake.None, InboxSubject.Review, InboxAnswerer.Reader, InboxPlace.Nothing },
        { NoticeKind.ReturnedToIntake, InboxQueue.TeamIntake, NoticeStake.None, InboxSubject.Intake, InboxAnswerer.Team, InboxPlace.Nothing },
        { NoticeKind.DailyCheckBroken, InboxQueue.Activity, NoticeStake.None, InboxSubject.DailyCheck, InboxAnswerer.Nobody, InboxPlace.DailyCheck },
    };

    [Theory]
    [MemberData(nameof(KINDS))]
    public void A_kind_keeps_its_queue_subject_answerer_and_place(NoticeKind kind, InboxQueue queue, NoticeStake waiting, InboxSubject subject, InboxAnswerer answerer, InboxPlace opens) =>
        Assert.Equal(new NoticeFacts(queue, opens, waiting, subject, answerer), NoticeFacts.Of(kind) with { LeastWeight = NoticeWeight.Other, IsMention = false, IsReplacedText = false, CanGroup = false, ShouldStandAlone = false, Reason = null, IsDecisionAnswer = false });

    [Fact]
    public void The_kinds_that_tell_of_a_mention_are_those_named_so() =>
        Assert.All(Enum.GetValues<NoticeKind>(), kind => Assert.Equal(kind.ToString().StartsWith("Mentioned", StringComparison.Ordinal), NoticeFacts.Of(kind).IsMention));

    [Fact]
    public void The_kinds_that_tell_of_a_replaced_text_are_those_named_so() =>
        Assert.All(Enum.GetValues<NoticeKind>(), kind => Assert.Equal(kind.ToString().EndsWith("DescriptionReplaced", StringComparison.Ordinal), NoticeFacts.Of(kind).IsReplacedText));

    [Fact]
    public void Only_a_replaced_task_description_gives_way_to_no_other_notice_of_its_task() =>
        Assert.Equal([NoticeKind.DescriptionReplaced], Enum.GetValues<NoticeKind>().Where(kind => NoticeFacts.Of(kind).ShouldStandAlone));

    [Fact]
    public void Only_these_kinds_tell_of_a_reason_or_of_an_answer_to_a_Decision_request()
    {
        Assert.Equal([(NoticeKind.Declined, ActivityKind.Declined), (NoticeKind.ReviewDeclined, ActivityKind.ReviewDeclined), (NoticeKind.ReturnedToIntake, ActivityKind.ReturnedToIntake), (NoticeKind.ExpectedDeliverableNotNeeded, ActivityKind.ExpectedDeliverableNotNeeded)],
            Enum.GetValues<NoticeKind>().Where(kind => NoticeFacts.Of(kind).Reason is not null).Select(kind => (kind, NoticeFacts.Of(kind).Reason!.Value)));
        Assert.Equal([NoticeKind.DecisionMade, NoticeKind.DecisionRevisionAsked, NoticeKind.ProposalDeclined], Enum.GetValues<NoticeKind>().Where(kind => NoticeFacts.Of(kind).IsDecisionAnswer));
    }

    [Fact]
    public void Only_these_kinds_fold_into_an_Inbox_group() =>
        Assert.Equal(
            [
                NoticeKind.Assigned, NoticeKind.LandedInIntake, NoticeKind.ReviewApproved, NoticeKind.Declined, NoticeKind.MergedAsDuplicate, NoticeKind.TriageTargetPassed,
                NoticeKind.BlockingTaskAdded, NoticeKind.BlockingTaskCompleted, NoticeKind.FormTaskUnassigned, NoticeKind.TaskCompleted, NoticeKind.TaskGivenAway,
                NoticeKind.RequestAssigned,
            ],
            Enum.GetValues<NoticeKind>().Where(kind => NoticeFacts.Of(kind).CanGroup));

    [Theory]
    [InlineData(NoticeStake.None, InboxQueue.Activity)]
    [InlineData(NoticeStake.Requester, InboxQueue.WaitingOnOthers)]
    [InlineData(NoticeStake.Assignee, InboxQueue.Activity)]
    [InlineData(NoticeStake.Requester | NoticeStake.Assignee, InboxQueue.WaitingOnOthers)]
    public void Only_a_recipient_with_a_waiting_stake_gets_the_notice_in_Waiting_on_others(NoticeStake stake, InboxQueue queue) =>
        Assert.Equal(queue, InboxItem.QueueOf(NoticeKind.Declined, stake));

    [Fact]
    public void What_asks_most_of_a_recipient_weighs_most()
    {
        (NoticeKind Kind, NoticeStake Stake)[][] weights =
        [
            [(NoticeKind.ReviewRequested, NoticeStake.None), (NoticeKind.DecisionLate, NoticeStake.Assignee), (NoticeKind.QuestionAsked, NoticeStake.Requester)],
            [(NoticeKind.Assigned, NoticeStake.Requester)],
            [(NoticeKind.LandedInIntake, NoticeStake.None), (NoticeKind.TeamReviewRequested, NoticeStake.None), (NoticeKind.TriageTargetPassed, NoticeStake.Requester)],
            [(NoticeKind.WorkRejected, NoticeStake.Requester), (NoticeKind.ReviewApproved, NoticeStake.Assignee), (NoticeKind.BlockingTaskCompleted, NoticeStake.Assignee)],
            [(NoticeKind.DueDateChanged, NoticeStake.Requester), (NoticeKind.DueDateChangeUndone, NoticeStake.Requester)],
            [(NoticeKind.MentionedYou, NoticeStake.Requester)],
            [(NoticeKind.MentionedYourTeam, NoticeStake.Assignee)],
            [(NoticeKind.MilestoneLate, NoticeStake.None), (NoticeKind.QuestionAnswered, NoticeStake.None), (NoticeKind.BlockingTaskAdded, NoticeStake.Assignee), (NoticeKind.LeftInConflict, NoticeStake.Assignee)],
            [(NoticeKind.DueDatePassedRequested, NoticeStake.Requester), (NoticeKind.DueDateExtendedPastRequested, NoticeStake.None), (NoticeKind.DueDateChangeUndone, NoticeStake.None)],
            [(NoticeKind.TaskCommented, NoticeStake.Requester)],
        ];

        Assert.Equal(Enum.GetValues<NoticeWeight>().Order(),
            weights.Select(alike => Assert.Single(alike.Select(told => NoticeFacts.WeightOf(told.Kind, InboxItem.QueueOf(told.Kind, told.Stake))).Distinct())));
    }
}
