using Hasana.Domain.AccessRequests;
using Hasana.Domain.Agents;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.Forms;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Dependencies;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Tasks;
using Hasana.Infrastructure.Teams;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Produces the notices that the caller's changes call for; of those one change produces about a task, each person's Inbox gets only the one that asks most of them, while a Notice channel may send another.</summary>
internal interface INoticeProducer
{
    /// <summary>Tells every workspace admin how a crawl of Asana ended.</summary>
    Task ProduceCrawlEndedAsync(CrawlEnding ending, CancellationToken cancellationToken);

    /// <summary>Tells every workspace admin how a load of the Raw crawl into Hasana ended.</summary>
    Task ProduceImportEndedAsync(ImportEnding ending, CancellationToken cancellationToken);

    /// <summary>Tells each signer that as many rows of the Asana project mapping await their sign-off as <paramref name="awaiting" /> counts for them, one notice for all their rows.</summary>
    Task ProduceMappingAwaitsSignOffAsync(MappingAwaiting awaiting, CancellationToken cancellationToken);

    /// <summary>Tells every workspace admin, apart from the signer, that the signer sent a row of the Asana project mapping back.</summary>
    Task ProduceMappingSentBackAsync(MappingSentBack sentBack, CancellationToken cancellationToken);

    /// <summary>Tells the person of <paramref name="connection" />, which is saved with the notice, that it was made.</summary>
    Task ProduceAgentConnectedAsync(AgentConnection connection, CancellationToken cancellationToken);

    /// <summary>Tells the person with <paramref name="assigneeId" /> that the caller assigned them <paramref name="task" />; nobody is told of assigning themselves.</summary>
    Task ProduceAssignedAsync(TaskItem task, long assigneeId, CancellationToken cancellationToken);

    /// <summary>
    ///     Tells the leads and Dispatchers of the team with <paramref name="teamId" />, or while it has neither the leads of the nearest team above with one, apart from the caller,
    ///     that <paramref name="task" /> landed in its Intake.
    /// </summary>
    Task ProduceLandedAsync(TaskItem task, long teamId, CancellationToken cancellationToken);

    /// <summary>
    ///     Tells the leads and Dispatchers of the team that owns the project of <paramref name="form" />, which must be loaded, and while it has no lead those of the nearest team above with one,
    ///     apart from the caller, that the Form made <paramref name="task" /> and assigned it to nobody.
    /// </summary>
    Task ProduceFormTaskUnassignedAsync(TaskItem task, Form form, CancellationToken cancellationToken);

    /// <summary>Tells the people asked to act for the team that owns the project of <paramref name="form" />, which must be loaded, that the Form took its last Outside request for the day.</summary>
    Task ProduceFormFullAsync(Form form, CancellationToken cancellationToken);

    /// <summary>Tells the workspace admins that Cloudflare Turnstile refuses the organisation's secret key.</summary>
    Task ProduceTurnstileRefusedAsync(CancellationToken cancellationToken);

    /// <summary>Tells the workspace admins that Slack refuses the organisation's connection.</summary>
    Task ProduceSlackRefusedAsync(CancellationToken cancellationToken);

    /// <summary>Tells the active workspace admins that <paramref name="check" /> cannot run.</summary>
    Task ProduceDailyCheckBrokenAsync(DailyCheck check, CancellationToken cancellationToken);

    /// <summary>Tells the person with <paramref name="personId" /> that Slack refuses messages to their account.</summary>
    Task ProduceSlackLinkRefusedAsync(long personId, CancellationToken cancellationToken);

    /// <summary>Tells the people asked to act for the team whose Intake <paramref name="rule" /> belongs to or that owns its project, whichever it has being loaded, that the Rule skips an action or does not run any more, as its <see cref="Rule.Health" /> says.</summary>
    Task ProduceRuleBrokenAsync(Rule rule, CancellationToken cancellationToken);

    /// <summary>Tells of each of <paramref name="placed" /> as <see cref="ProduceAssignedAsync" /> does when it goes to a person, else as <see cref="ProduceLandedAsync" /> does, in the same queries however many there are.</summary>
    Task ProducePlacedAsync(IReadOnlyCollection<PlacedTask> placed, CancellationToken cancellationToken);

    /// <summary>
    ///     Tells the leads and Dispatchers of the team left, and while it has no lead but the one leaving those of the nearest team
    ///     above with one, apart from the caller, that there are tasks to reassign; says nothing of a person already deactivated or
    ///     with no open task in that team.
    /// </summary>
    Task ProduceDepartureAsync(Departure departure, CancellationToken cancellationToken);

    /// <summary>Tells the reviewers of <paramref name="asks" />, apart from the caller, that they are asked to review <paramref name="task" />, one notice per person for all rounds asked together.</summary>
    Task ProduceReviewRequestedAsync(TaskItem task, IReadOnlyList<ReviewAsk> asks, CancellationToken cancellationToken);

    /// <summary>Tells the reviewers of <paramref name="ask" />, apart from the caller, that the files of its round of <paramref name="task" /> changed and it waits for them anew.</summary>
    Task ProduceReviewFilesChangedAsync(TaskItem task, ReviewAsk ask, CancellationToken cancellationToken);

    /// <summary>Tells those <see cref="ProduceLandedAsync" /> tells, that the caller returned <paramref name="task" /> to the Intake of the team with <paramref name="teamId" />.</summary>
    Task ProduceReturnedAsync(TaskItem task, long teamId, CancellationToken cancellationToken);

    /// <summary>Tells the assignee of <paramref name="task" />, or its review's Author while it has none, which verdict a reviewer gave, with those told of the ones it takes the place of, those its words mention, who are told only of the mention, and the Requester of work it rejected; nobody is told of their own.</summary>
    Task ProduceVerdictAsync(TaskItem task, VerdictGiven given, CancellationToken cancellationToken);

    /// <summary>Tells the assignee of <paramref name="task" />, or the round's Author while it has none, what GitHub came to on a pull request.</summary>
    Task ProducePullRequestAsync(TaskItem task, PullRequestNotice pull, CancellationToken cancellationToken);

    /// <summary>Tells the decider named by <paramref name="ask" />, apart from the caller, that they are asked to decide on <paramref name="task" />.</summary>
    Task ProduceDecisionRequestedAsync(TaskItem task, DecisionAsk ask, CancellationToken cancellationToken);

    /// <summary>Tells the Author of <paramref name="round" /> and the assignee of <paramref name="task" />, apart from the decider, what was decided.</summary>
    Task ProduceDecisionAsync(TaskItem task, DecisionRound round, CancellationToken cancellationToken);

    /// <summary>Tells those whom the context of a Decision request on <paramref name="task" />, or the words of its decider, mention.</summary>
    Task ProduceDecisionMentionsAsync(TaskItem task, DecisionMentions mentions, CancellationToken cancellationToken);

    /// <summary>
    ///     Tells those <paramref name="mentioned" /> in the new <paramref name="comment" /> as <see cref="ProduceMentionsAsync" /> does, and, unless a Rule wrote it, the assignee, the
    ///     Requester and the Followers of its task whom that does not tell, apart from its author.
    /// </summary>
    Task ProduceCommentAsync(Comment comment, IReadOnlyList<MentionLink> mentioned, CancellationToken cancellationToken);

    /// <summary>
    ///     Has each item that joins <paramref name="comment" />, just deleted or restored within an open change holding its task, tell of the newest comment it joins that
    ///     stands; one left with none stays as it is.
    /// </summary>
    Task RetellCommentAsync(Comment comment, CancellationToken cancellationToken);

    /// <summary>
    ///     Tells the people among <paramref name="mentioned" />, new to <paramref name="comment" />, and the leads and Dispatchers of the teams there, apart from its author
    ///     and anyone deactivated; each is told once, a person named by the comment before a team's lead or Dispatcher.
    /// </summary>
    Task ProduceMentionsAsync(Comment comment, IReadOnlyList<MentionLink> mentioned, CancellationToken cancellationToken);

    /// <summary>
    ///     Tells whoever is among <paramref name="mentioned" />, new to the description of <paramref name="task" />, as
    ///     <see cref="ProduceMentionsAsync" /> does for a comment, apart from the caller, who wrote it.
    /// </summary>
    Task ProduceDescriptionMentionsAsync(TaskItem task, IReadOnlyList<MentionLink> mentioned, CancellationToken cancellationToken);

    /// <summary>
    ///     Tells whoever the description of each of <paramref name="tasks" /> mentions, as <see cref="ProduceMentionsAsync" /> does for a comment, apart from the caller,
    ///     who made it with that description, in the same queries however many there are.
    /// </summary>
    Task ProduceNewTaskMentionsAsync(IReadOnlyCollection<MentioningTask> tasks, CancellationToken cancellationToken);

    /// <summary>Tells the people among <paramref name="mentioned" />, new to the Project description of <paramref name="project" />, apart from the caller, who wrote it.</summary>
    Task ProduceProjectDescriptionMentionsAsync(Project project, IReadOnlyList<MentionLink> mentioned, CancellationToken cancellationToken);

    /// <summary>
    ///     Tells each person <paramref name="made" /> concerns, apart from the caller, the first of these that holds for them: they own the project, they are a member of it,
    ///     its description mentions them, or it is past its Target finish and they are who <see cref="ProducePastTargetFinishAsync" /> tells.
    /// </summary>
    Task ProduceMadeFromTemplateAsync(MadeFromTemplate made, CancellationToken cancellationToken);

    /// <summary>Tells the people among <paramref name="mentioned" />, new to the text of <paramref name="update" />, apart from the caller.</summary>
    Task ProduceStatusUpdateMentionsAsync(StatusUpdate update, IReadOnlyList<MentionLink> mentioned, CancellationToken cancellationToken);

    /// <summary>Tells the author of the Status update <paramref name="comment" /> is on, and those among <paramref name="mentioned" />, whom it mentions, of it, apart from the caller; an author it mentions is told only of the mention.</summary>
    Task ProduceStatusUpdateCommentAsync(StatusUpdateComment comment, IReadOnlyList<MentionLink> mentioned, CancellationToken cancellationToken);

    /// <summary>Tells the people among <paramref name="mentioned" />, new to <paramref name="comment" /> on a Status update since it was edited, apart from the caller.</summary>
    Task ProduceStatusUpdateCommentMentionsAsync(StatusUpdateComment comment, IReadOnlyList<MentionLink> mentioned, CancellationToken cancellationToken);

    /// <summary>Tells the people and teams among <paramref name="mentioned" />, new to the why of <paramref name="decision" />; Followers of its linked tasks are not told.</summary>
    Task ProduceRecordedDecisionMentionsAsync(RecordedDecision decision, IReadOnlyList<MentionLink> mentioned, CancellationToken cancellationToken);

    /// <summary>Tells the decider, the asker and the assignee of each Decision <paramref name="notice" /> names that it was superseded or stands again, apart from the caller.</summary>
    Task ProduceSupersedingAsync(SupersedingNotice notice, CancellationToken cancellationToken);

    /// <summary>
    ///     Tells the assignee of the blocked task of each of <paramref name="links" />, whose tasks are loaded, unless that is the caller, that it now waits on a blocking
    ///     task that is still open, and, for those <paramref name="inConflict" />, that their dates are in conflict.
    /// </summary>
    Task ProduceBlockingTasksAddedAsync(IReadOnlyCollection<Dependency> links, IReadOnlySet<Dependency> inConflict, CancellationToken cancellationToken);

    /// <summary>Tells the assignee of each of <paramref name="blocked" />, unless that is the caller, that a finish to start blocking task of it was completed.</summary>
    Task ProduceBlockingTaskCompletedAsync(IReadOnlyCollection<TaskItem> blocked, CancellationToken cancellationToken);

    /// <summary>
    ///     Tells the assignee of each task with an id in <paramref name="taskIds" />, unless that is the caller, that a date change left it in conflict, when it is
    ///     open and still in conflict.
    /// </summary>
    Task ProduceLeftInConflictAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken);

    /// <summary>Tells the assignee of <paramref name="task" />, unless that is the caller, that its Expected deliverables changed.</summary>
    Task ProduceExpectedChangedAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>Tells the people <paramref name="last" /> names that nothing they expect on its task is missing any more, as whoever handed the last one over.</summary>
    Task ProduceExpectedHandedOverAsync(LastHandedOver last, CancellationToken cancellationToken);

    /// <summary>Tells the people with <paramref name="askingPersonIds" />, the caller aside, that <paramref name="expected" />, with its task and kind loaded, was marked Not needed.</summary>
    Task ProduceExpectedNotNeededAsync(ExpectedDeliverable expected, IReadOnlySet<long> askingPersonIds, CancellationToken cancellationToken);

    /// <summary>Tells the assignee of the task of <paramref name="infected" />, if it has one, that malware was found in the file and what is missing again.</summary>
    Task ProduceExpectedFileInfectedAsync(InfectedHandOver infected, CancellationToken cancellationToken);

    /// <summary>
    ///     Tells of the move of the Due date <paramref name="change" /> holds, and of the tasks its token left in conflict that no other change of the token told
    ///     of first, within an open change holding its task. Its late Milestone and its new dependency are told of by
    ///     <see cref="IMilestoneNews.TellHeldAsync" /> and <see cref="IDependencyEdits.TellHeldWaitingAsync" />.
    /// </summary>
    Task ProduceHeldAsync(DateChange change, CancellationToken cancellationToken);

    /// <summary>
    ///     Tells the person <paramref name="given" /> was taken from who has it now, and, the first time it leaves an Intake for a person, its Requester
    ///     who that is; neither when they are the caller, nor a Requester it was given to.
    /// </summary>
    Task ProduceGivenAsync(GivenTask given, CancellationToken cancellationToken);

    /// <summary>Tells the assignee of <paramref name="task" /> that it is due or late, as <paramref name="kind" /> says.</summary>
    Task ProduceDueAsync(TaskItem task, NoticeKind kind, CancellationToken cancellationToken);

    /// <summary>Sends the notices <paramref name="change" /> holds, within an open change holding its task.</summary>
    Task ProduceHeldAsync(AssignmentChange change, CancellationToken cancellationToken);

    /// <summary>Tells the Requester of <paramref name="task" />, if it has one other than the caller, what the caller did to it.</summary>
    Task ProduceToRequesterAsync(TaskItem task, NoticeKind kind, CancellationToken cancellationToken);

    /// <summary>Does as <see cref="ProduceToRequesterAsync" /> for each of <paramref name="tasks" />, in the same queries however many there are.</summary>
    Task ProduceToRequestersAsync(IReadOnlyCollection<TaskItem> tasks, NoticeKind kind, CancellationToken cancellationToken);

    /// <summary>Tells the Requester of each of <paramref name="completed" /> and those of its asking side it names, all but the caller, that it was completed and what was missing, in the same queries however many there are.</summary>
    Task ProduceCompletedAsync(IReadOnlyCollection<CompletedTask> completed, CancellationToken cancellationToken);

    /// <summary>Tells the Requester of <paramref name="task" />, unless that is the caller, that it asks them something; the task has a Requester.</summary>
    Task ProduceQuestionAsync(TaskItem task, Comment question, CancellationToken cancellationToken);

    /// <summary>
    ///     Tells whoever asked the Requester of <paramref name="task" /> a question, for a Rule of an Intake the leads and Dispatchers of its team, that
    ///     <paramref name="answer" /> answers it, apart from its author.
    /// </summary>
    Task ProduceAnswerAsync(TaskItem task, Comment answer, CancellationToken cancellationToken);

    /// <summary>Tells the Requester of a move of the Due date and, when it passed the Requested date, the leads.</summary>
    Task ProduceDueDateChangeAsync(TaskItem task, DueDateNotice change, CancellationToken cancellationToken);

    /// <summary>Tells those <see cref="ProduceDueDateChangeAsync" /> told that the move was undone.</summary>
    Task ProduceDueDateChangeUndoneAsync(TaskItem task, DueDateNotice change, CancellationToken cancellationToken);

    /// <summary>
    ///     Tells the Requester of <paramref name="task" /> and the assignee team's leads, the caller too, that waiting moved its Due date by
    ///     <paramref name="due" />, past the Requested date.
    /// </summary>
    Task ProduceDueDateExtendedAsync(TaskItem task, DateMove due, CancellationToken cancellationToken);

    /// <summary>Tells the leads and Dispatchers of <paramref name="teamId" />, or the nearest ancestor leads if it has none, that <paramref name="task" /> passed the triage target.</summary>
    Task ProduceTriageTargetPassedAsync(TaskItem task, long teamId, CancellationToken cancellationToken);

    /// <summary>Reminds the Project owner, or with none those <see cref="ProduceStatusLateAsync" /> tells, that a Status update is due.</summary>
    Task ProduceStatusUpdateDueAsync(Project project, CancellationToken cancellationToken);

    /// <summary>Tells the owning team's own lead and Dispatchers and, while it has no lead, the leads of the nearest team above with one, that the project is Status late, or that they owe its late Status update.</summary>
    Task ProduceStatusLateAsync(Project project, CancellationToken cancellationToken);

    /// <summary>
    ///     Tells the Project owner and the owning team's own lead, or the nearest ancestor lead while it has none, that the project passed its Target finish, all
    ///     but the person with <paramref name="changedById" /> whose change made it passed; null when time did.
    /// </summary>
    Task ProducePastTargetFinishAsync(Project project, long? changedById, CancellationToken cancellationToken);

    /// <summary>
    ///     Tells the Project owner of the Milestone's owning project, which <paramref name="milestone" /> has loaded, or with none the owning team's own lead
    ///     and Dispatchers or the nearest ancestor lead, that the Milestone passed its date by a change of
    ///     <paramref name="maker" />, who is not told, or by Hasana when time did.
    /// </summary>
    Task ProduceMilestoneLateAsync(TaskItem milestone, Maker maker, CancellationToken cancellationToken);

    /// <summary>Tells the leads and Dispatchers of the team named by <paramref name="ask" />, or the nearest ancestor leads if it has none, that Work review rounds await routing.</summary>
    Task ProduceTeamReviewRequestedAsync(TaskItem task, TeamReviewAsk ask, CancellationToken cancellationToken);

    /// <summary>Tells the leads and Dispatchers of the team named by <paramref name="ask" />, or the nearest ancestor leads if it has none, that a Decision request awaits routing.</summary>
    Task ProduceTeamDecisionRequestedAsync(TaskItem task, TeamDecisionAsk ask, CancellationToken cancellationToken);

    /// <summary>Tells the new reviewer and the deliverable's Author that a reviewer handed the review to a teammate.</summary>
    Task ProduceReviewHandedAsync(TaskItem task, ReviewHandOffNotice handOff, CancellationToken cancellationToken);

    /// <summary>Sends <paramref name="reminders" /> of review and decision dates on <paramref name="task" />, each person getting one of a kind.</summary>
    Task ProduceRemindersAsync(TaskItem task, IReadOnlyList<Reminder> reminders, CancellationToken cancellationToken);

    /// <summary>Tells the person with <paramref name="personId" />, apart from the caller, that they are the Project owner of the project with <paramref name="projectId" />.</summary>
    Task ProduceNamedOwnerAsync(long projectId, long personId, CancellationToken cancellationToken);

    /// <summary>Tells each person among <paramref name="personIds" />, apart from the caller, that they were added as a Project member of the project with <paramref name="projectId" />.</summary>
    Task ProduceAddedToProjectAsync(long projectId, IReadOnlyCollection<long> personIds, CancellationToken cancellationToken);

    /// <summary>Tells each person among <paramref name="personIds" />, apart from the caller, that they were added as a Portfolio member of the portfolio with <paramref name="portfolioId" />.</summary>
    Task ProduceAddedToPortfolioAsync(long portfolioId, IReadOnlyCollection<long> personIds, CancellationToken cancellationToken);

    /// <summary>Tells the person with <paramref name="personId" />, apart from the caller, that they were named owner of the goal with <paramref name="goalId" />.</summary>
    Task ProduceNamedGoalOwnerAsync(long goalId, long personId, CancellationToken cancellationToken);

    /// <summary>Tells each person among <paramref name="personIds" />, apart from the caller, that they were added as a Goal member of the goal with <paramref name="goalId" />.</summary>
    Task ProduceAddedToGoalAsync(long goalId, IReadOnlyCollection<long> personIds, CancellationToken cancellationToken);

    /// <summary>Tells the owner of <paramref name="goal" />, apart from the caller, that it was closed with <paramref name="result" />.</summary>
    Task ProduceGoalClosedAsync(Goal goal, GoalStatus result, CancellationToken cancellationToken);

    /// <summary>Tells the owner of <paramref name="goal" />, apart from the caller, that it was reopened.</summary>
    Task ProduceGoalReopenedAsync(Goal goal, CancellationToken cancellationToken);

    /// <summary>Tells the owner of <paramref name="goal" />, apart from the caller, that it was deleted.</summary>
    Task ProduceGoalDeletedAsync(Goal goal, CancellationToken cancellationToken);

    /// <summary>
    ///     Sends the reminder <paramref name="kind" /> of <paramref name="goal" /> to its owner, or with none to the team's own lead and Dispatchers or the nearest
    ///     lead above, and to the workspace admins for an Organisation goal.
    /// </summary>
    Task ProduceGoalReminderAsync(Goal goal, NoticeKind kind, CancellationToken cancellationToken);

    /// <summary>Tells the people <paramref name="mentions" /> holds, and the leads and Dispatchers of the teams, apart from the caller and whoever is told already.</summary>
    Task ProduceGoalStatusUpdateMentionsAsync(GoalStatusUpdateMentions mentions, CancellationToken cancellationToken);

    /// <summary>Tells the people of <paramref name="told" /> that words they had saved in a description were replaced.</summary>
    Task ProduceDescriptionReplacedAsync(ReplacedDescriptionNotice told, CancellationToken cancellationToken);

    /// <summary>Tells the people among <paramref name="mentioned" />, new to <paramref name="goal" />'s description, and the leads and Dispatchers of the teams among them.</summary>
    Task ProduceGoalDescriptionMentionsAsync(Goal goal, IReadOnlyList<MentionLink> mentioned, CancellationToken cancellationToken);

    /// <summary>Tells the people who answer for the team with <paramref name="teamId" />, or the workspace admins when it is null, apart from the requester, of the saved <paramref name="request" />.</summary>
    Task ProduceAccessRequestedAsync(AccessRequest request, long? teamId, CancellationToken cancellationToken);

    /// <summary>Tells the requester, and nobody else, that the caller granted or declined the saved <paramref name="request" />.</summary>
    Task ProduceAccessAnsweredAsync(AccessRequest request, CancellationToken cancellationToken);

    /// <summary>Tells whoever uploaded <paramref name="file" />, and nobody else, that malware was found in it.</summary>
    Task ProduceFileInfectedAsync(Attachment file, CancellationToken cancellationToken);

    /// <summary>Tells the Author of <paramref name="round" /> that a reviewer declined to review it.</summary>
    Task ProduceReviewDeclinedAsync(TaskItem task, ReviewRound round, CancellationToken cancellationToken);

    /// <summary>Tells whoever has the move on each of <paramref name="stalls" /> of <paramref name="task" />, once for the task, that it cannot go on without a person who was deactivated or became the assignee.</summary>
    Task ProduceStalledAsync(TaskItem task, IReadOnlyList<Stall> stalls, CancellationToken cancellationToken);

    /// <summary>Tells the people <paramref name="round" /> names that its maker asks them to answer it, in place of what they were told of that before.</summary>
    Task ProduceWizardRoundAskedAsync(WizardRoundNotice round, CancellationToken cancellationToken);

    /// <summary>Tells the people <paramref name="round" /> names that its maker finished it.</summary>
    Task ProduceWizardRoundFinishedAsync(WizardRoundNotice round, CancellationToken cancellationToken);
}

internal readonly record struct ReviewAsk(ReviewRound Round, IReadOnlyList<long> ReviewerIds);

internal readonly record struct TeamReviewAsk(long TeamId, IReadOnlyList<ReviewRound> Rounds);

/// <summary>A verdict just given, and those its words mention.</summary>
internal readonly record struct VerdictGiven(ReviewVerdict Verdict, IReadOnlyList<MentionLink> Mentioned)
{
    /// <summary>The ids of those told of the verdicts it takes the place of who may still read the task; none for a first one.</summary>
    public IReadOnlyList<long> ToldBeforeIds { get; init; } = [];

    /// <summary>The id of the Requester, who is told that the verdict rejected the work; null when it did not.</summary>
    public long? RejectedForId { get; init; }
}

/// <summary>Those a text of <paramref name="Round" /> mentions, and the ids of the people told of the same change already.</summary>
internal readonly record struct DecisionMentions(DecisionRound Round, IReadOnlyList<MentionLink> Mentioned, params long[] AlreadyTold)
{
    /// <summary>Whether the text is what the decider said, rather than the context.</summary>
    public bool IsInAnswer { get; init; }
}

internal readonly record struct DecisionAsk(DecisionRound Round, long DeciderId);

internal readonly record struct TeamDecisionAsk(DecisionRound Round, long TeamId);

internal readonly record struct ReviewHandOffNotice(ReviewRound Round, long NewReviewerId);

/// <summary>What GitHub came to on a pull request a round of <paramref name="AuthorId" /> is about, and the requester to tell if it rejected the task.</summary>
internal readonly record struct PullRequestNotice(NoticeKind Kind, long AuthorId, long? RequesterId = null);
