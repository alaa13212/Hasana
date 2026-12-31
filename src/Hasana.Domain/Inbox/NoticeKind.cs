namespace Hasana.Domain.Inbox;

/// <summary>What a notice tells its recipient.</summary>
public enum NoticeKind
{
    /// <summary>The task was assigned to the recipient.</summary>
    Assigned,

    /// <summary>A comment on the task, its description, a verdict or a Decision mentions the recipient.</summary>
    MentionedYou,

    /// <summary>A comment on the task, its description, a verdict or a Decision mentions a team the recipient leads or dispatches.</summary>
    MentionedYourTeam,

    /// <summary>A task landed in the Intake of a team the recipient leads or dispatches, or of a team below with neither a lead nor a Dispatcher when theirs is the nearest led.</summary>
    LandedInIntake,

    /// <summary>The recipient is asked to review the task, for a first round or a later one.</summary>
    ReviewRequested,

    /// <summary>A reviewer approved the recipient's work.</summary>
    ReviewApproved,

    /// <summary>A reviewer requested changes to the recipient's work.</summary>
    ReviewChangesRequested,

    /// <summary>A reviewer rejected the recipient's work.</summary>
    ReviewRejected,

    /// <summary>A reviewer commented on the recipient's work without deciding.</summary>
    ReviewCommented,

    /// <summary>The recipient, who asked for the task, is asked a question about it.</summary>
    QuestionAsked,

    /// <summary>The task the recipient asked for was declined.</summary>
    Declined,

    /// <summary>The task the recipient asked for was closed as a duplicate of another.</summary>
    MergedAsDuplicate,

    /// <summary>The recipient is asked to decide, for a first round or a later one.</summary>
    DecisionRequested,

    /// <summary>A decider picked an option or wrote the answer.</summary>
    DecisionMade,

    /// <summary>A decider asked for the question to be revised and asked again.</summary>
    DecisionRevisionAsked,

    /// <summary>A decider declined the proposal.</summary>
    ProposalDeclined,

    /// <summary>A client was connected as the recipient's agent.</summary>
    AgentConnected,

    /// <summary>Someone left a team the recipient leads or dispatches, or was deactivated, with open tasks assigned to them there.</summary>
    LeftTeam,

    /// <summary>The Due date on a task the recipient asked for was changed or set to differ from the Requested date.</summary>
    DueDateChanged,

    /// <summary>The Due date on a task of a team the recipient leads moved past the Requested date.</summary>
    DueDatePassedRequested,

    /// <summary>An item in the Intake of a team the recipient leads or dispatches passed the team's triage target.</summary>
    TriageTargetPassed,

    /// <summary>A team the recipient leads or dispatches is asked to review a task.</summary>
    TeamReviewRequested,

    /// <summary>A team the recipient leads or dispatches is asked to decide on a task.</summary>
    TeamDecisionRequested,

    /// <summary>A reviewer handed a review on the recipient's submission to a teammate.</summary>
    ReviewHanded,

    /// <summary>A reviewer declined to review the recipient's submission.</summary>
    ReviewDeclined,

    /// <summary>The recipient's verdict is wanted by the next working day.</summary>
    ReviewDueSoon,

    /// <summary>The date the recipient's verdict was wanted by has passed.</summary>
    ReviewLate,

    /// <summary>A review the recipient asked for passed its date.</summary>
    ReviewLateForAuthor,

    /// <summary>A review an unrouted team led or dispatched by the recipient is asked for is due by the next working day.</summary>
    TeamReviewDueSoon,

    /// <summary>A review an unrouted team led or dispatched by the recipient is asked for passed its date.</summary>
    TeamReviewLate,

    /// <summary>The recipient's decision is wanted by the next working day.</summary>
    DecisionDueSoon,

    /// <summary>The date the recipient's decision was wanted by has passed.</summary>
    DecisionLate,

    /// <summary>A Decision request the recipient asked passed its date.</summary>
    DecisionLateForAuthor,

    /// <summary>A decision an unrouted team led or dispatched by the recipient is asked for is due by the next working day.</summary>
    TeamDecisionDueSoon,

    /// <summary>A decision an unrouted team led or dispatched by the recipient is asked for passed its date.</summary>
    TeamDecisionLate,

    /// <summary>The work of a task the recipient asked for was rejected by its review.</summary>
    WorkRejected,

    /// <summary>A task the recipient asked for, its work rejected by its review, was closed as Rejected.</summary>
    ClosedAsRejected,

    /// <summary>Waiting on reviewers or a decider moved the Due date of a task the recipient asked for, or of their team, past the Requested date.</summary>
    DueDateExtendedPastRequested,

    /// <summary>GitHub approved, or merged, a pull request the recipient submitted or is assigned.</summary>
    PullRequestApproved,

    /// <summary>Changes were requested on GitHub to a pull request the recipient submitted or is assigned.</summary>
    PullRequestChangesRequested,

    /// <summary>A pull request the recipient submitted, is assigned or asked for was closed unmerged.</summary>
    PullRequestClosed,

    /// <summary>A file the recipient uploaded was found to hold malware.</summary>
    FileInfected,

    /// <summary>The crawl of Asana finished.</summary>
    CrawlFinished,

    /// <summary>The crawl of Asana failed.</summary>
    CrawlFailed,

    /// <summary>An import from the Raw crawl into Hasana finished.</summary>
    ImportFinished,

    /// <summary>An import from the Raw crawl into Hasana failed and what it had added was removed.</summary>
    ImportFailed,

    /// <summary>The Requester answered a question the recipient asked, or one a Rule asked for the Intake of a team whose leads and Dispatchers the recipient is among.</summary>
    QuestionAnswered,

    /// <summary>Rows of the Asana project mapping await the recipient's sign-off.</summary>
    MappingAwaitsSignOff,

    /// <summary>A signer sent a row of the Asana project mapping back.</summary>
    MappingSentBack,

    /// <summary>A Project description mentions the recipient.</summary>
    MentionedInProject,

    /// <summary>A Project description mentions a team the recipient leads or dispatches for.</summary>
    MentionedYourTeamInProject,

    /// <summary>Someone else made a task assigned to the recipient wait on a blocking task that is still open, by a finish to start dependency.</summary>
    BlockingTaskAdded,

    /// <summary>The recipient was named Project owner.</summary>
    NamedProjectOwner,

    /// <summary>The recipient was added as a Project member.</summary>
    AddedToProject,

    /// <summary>A Status update mentioned the recipient.</summary>
    MentionedInStatusUpdate,

    /// <summary>A Status update mentioned a team the recipient leads or dispatches.</summary>
    MentionedYourTeamInStatusUpdate,

    /// <summary>A move of the Due date the recipient was told of was undone.</summary>
    DueDateChangeUndone,

    /// <summary>A finish to start blocking task of a task assigned to the recipient was completed.</summary>
    BlockingTaskCompleted,

    /// <summary>
    ///     Someone else moved dates and left a task assigned to the recipient in conflict with a task it waits on: a task it waits on, or the task itself, earlier
    ///     than its blocking task allows.
    /// </summary>
    LeftInConflict,

    /// <summary>
    ///     Someone else made a task assigned to the recipient wait on a blocking task that is still open, by a finish to start dependency that leaves their
    ///     dates in conflict; sent in place of <see cref="BlockingTaskAdded" />.
    /// </summary>
    BlockingTaskAddedInConflict,

    /// <summary>An import from the Raw crawl into Hasana failed in its link step and kept what it had added.</summary>
    ImportLinksFailed,

    /// <summary>Someone commented on a Status update the recipient posted.</summary>
    CommentedOnStatusUpdate,

    /// <summary>A comment on a Status update mentioned the recipient.</summary>
    MentionedInStatusUpdateComment,

    /// <summary>A comment on a Status update mentioned a team the recipient leads or dispatches.</summary>
    MentionedYourTeamInStatusUpdateComment,

    /// <summary>A Status update the recipient owes for a Delivery project is due.</summary>
    StatusUpdateDue,

    /// <summary>A Delivery project of a team the recipient leads or dispatches for went Status late.</summary>
    StatusLate,

    /// <summary>The why of a Recorded decision mentioned the recipient.</summary>
    MentionedInRecordedDecision,

    /// <summary>The why of a Recorded decision mentioned a team the recipient leads or dispatches.</summary>
    MentionedYourTeamInRecordedDecision,

    /// <summary>A Delivery project the recipient owns, or whose owning team they lead, passed its Target finish while open.</summary>
    PastTargetFinish,

    /// <summary>A Recorded decision came to supersede the Decision on a task the recipient decided, asked it of or is assigned.</summary>
    DecisionSuperseded,

    /// <summary>The Recorded decision that superseded the Decision on a task the recipient decided, asked it of or is assigned stopped superseding it.</summary>
    DecisionStandsAgain,

    /// <summary>The recipient was added as a Portfolio member.</summary>
    AddedToPortfolio,

    /// <summary>A Milestone of a project the recipient owns, or whose owning team they lead or dispatch for with no Project owner, passed its date while open.</summary>
    MilestoneLate,

    /// <summary>Someone asked for access to an item of a team the recipient leads or dispatches, or is asked to answer for, or, as a workspace admin, to an Organisation goal.</summary>
    AccessRequested,

    /// <summary>The recipient's Access request was granted.</summary>
    AccessGranted,

    /// <summary>The recipient's Access request was declined.</summary>
    AccessDeclined,

    /// <summary>The recipient was named Goal owner.</summary>
    NamedGoalOwner,

    /// <summary>A goal's description mentioned the recipient.</summary>
    MentionedInGoal,

    /// <summary>A goal's description mentioned a team the recipient leads or dispatches.</summary>
    MentionedYourTeamInGoal,

    /// <summary>The recipient was added as a Goal member.</summary>
    AddedToGoal,

    /// <summary>Someone else closed the recipient's goal.</summary>
    GoalClosed,

    /// <summary>Someone else reopened the recipient's goal.</summary>
    GoalReopened,

    /// <summary>Someone else deleted the recipient's goal.</summary>
    GoalDeleted,

    /// <summary>A goal's Status update mentioned the recipient.</summary>
    MentionedInGoalStatusUpdate,

    /// <summary>A goal's Status update mentioned a team the recipient leads or dispatches.</summary>
    MentionedYourTeamInGoalStatusUpdate,

    /// <summary>Someone sent a Form of a team the recipient leads or dispatches that assigns its tasks to nobody.</summary>
    FormTaskUnassigned,

    /// <summary>The recipient is asked to answer a Wizard round, for the first time or again.</summary>
    WizardRoundAsked,

    /// <summary>Someone finished a Wizard round the recipient asked them to answer, or added.</summary>
    WizardRoundFinished,

    /// <summary>A Public form of a team the recipient leads or dispatches, or of a team below with neither a lead nor a Dispatcher when theirs is the nearest led, took its last Outside request for the day.</summary>
    FormFullToday,

    /// <summary>Cloudflare Turnstile came to refuse the organisation's secret key, which the recipient, a workspace admin, can change.</summary>
    TurnstileRefused,

    /// <summary>A Rule of a team's Intake, or of a project of a team, that the recipient leads or dispatches, or of a team below with neither a lead nor a Dispatcher when theirs is the nearest led, skips an action that needs something that is gone.</summary>
    RuleSkipsAction,

    /// <summary>As <see cref="RuleSkipsAction" />, for a Rule that does not run any more.</summary>
    RuleStopped,

    /// <summary>A goal the recipient owns, or without an owner answers for, owes a Status update.</summary>
    GoalStatusUpdateDue,

    /// <summary>The Goal period of an open goal the recipient owns, or without an owner answers for, is ending.</summary>
    GoalPeriodEnding,

    /// <summary>As <see cref="GoalPeriodEnding" />, of a goal that also owes a Status update.</summary>
    GoalPeriodEndingWithUpdateDue,

    /// <summary>Slack came to refuse the organisation's connection, which the recipient, a workspace admin, can repair.</summary>
    SlackRefused,

    /// <summary>Slack came to refuse messages to the recipient's Slack account, which they can link again.</summary>
    SlackLinkRefused,

    /// <summary>People gave the task an Appreciation that thanks the recipient, who was its assignee then.</summary>
    Appreciated,

    /// <summary>A Delivery project of a team the recipient leads or dispatches for went Status late, and the recipient owes the Status update.</summary>
    OwedStatusLate,

    /// <summary>A save of a task's description replaced words the recipient had saved in it.</summary>
    DescriptionReplaced,

    /// <summary>A save of a Project description replaced words the recipient had saved in it.</summary>
    ProjectDescriptionReplaced,

    /// <summary>A save of a goal's description replaced words the recipient had saved in it.</summary>
    GoalDescriptionReplaced,

    /// <summary>A save of the description of a project template, or of a task of a Task template, replaced words the recipient had saved in it.</summary>
    TemplateDescriptionReplaced,

    /// <summary>A person was deactivated without whose Approve or decision a request cannot go on that the recipient made, or that is about a task of a team they lead or answer for while its Author is deactivated too.</summary>
    AskedPersonDeactivated,

    /// <summary>Someone other than a Rule commented on a task the recipient is assigned, asked for or follows, without mentioning them.</summary>
    TaskCommented,

    /// <summary>A task was completed, by hand or by its review: the recipient asked for it and it is no Milestone, or they are of its asking side and items they expect were missing.</summary>
    TaskCompleted,

    /// <summary>The recipient's task was given to another person or sent to a team.</summary>
    TaskGivenAway,

    /// <summary>The task the recipient asked for left an Intake for the first time, given to a person.</summary>
    RequestAssigned,

    /// <summary>The Due date of a task assigned to the recipient is today.</summary>
    TaskDue,

    /// <summary>The Due date of a task the recipient was assigned by then has passed.</summary>
    TaskLate,

    /// <summary>Somebody changed the attachments of a review round, and the round waits for the recipient's verdict anew.</summary>
    ReviewFilesChanged,

    /// <summary>The assignee of a task sent it back to the Intake of a team the recipient triages for, with a note.</summary>
    ReturnedToIntake,

    /// <summary>A Daily check came to be unable to run, which the recipient, a workspace admin, can repair.</summary>
    DailyCheckBroken,

    /// <summary>Somebody changed the Expected deliverables of a task assigned to the recipient.</summary>
    ExpectedDeliverablesChanged,

    /// <summary>Somebody handed over the last missing Expected deliverable of a task the recipient asks for.</summary>
    ExpectedDeliverablesHandedOver,

    /// <summary>Somebody marked an Expected deliverable of a task the recipient asks for Not needed.</summary>
    ExpectedDeliverableNotNeeded,

    /// <summary>Malware was found in the file that Expected deliverables of a task assigned to the recipient were handed over as, which are missing again.</summary>
    ExpectedFileInfected,

    /// <summary>A task was given to a reviewer of one of its Expected deliverables, whose review the recipient asked for or leads in place of its Author, and it cannot go on until somebody else is asked.</summary>
    ReviewerBecameAssignee,
}
