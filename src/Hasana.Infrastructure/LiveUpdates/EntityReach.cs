using Hasana.Application.LiveUpdates;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Activity;
using Hasana.Domain.Agents;
using Hasana.Domain.Attachments;
using Hasana.Domain.Capacity;
using Hasana.Domain.Comments;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.DailyRoutines;
using Hasana.Domain.Drafts;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Hasana.Domain.GitHub;
using Hasana.Domain.Goals;
using Hasana.Domain.HomePages;
using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Domain.Invites;
using Hasana.Domain.Jobs;
using Hasana.Domain.Organisations;
using Hasana.Domain.PasswordResets;
using Hasana.Domain.People;
using Hasana.Domain.Pins;
using Hasana.Domain.Portfolios;
using Hasana.Domain.PrivateNotes;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Push;
using Hasana.Domain.Reports;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Domain.SavedSearches;
using Hasana.Domain.SignIn;
using Hasana.Domain.Slack;
using Hasana.Domain.Tasks;
using Hasana.Domain.TaskTemplates;
using Hasana.Domain.Teams;
using Hasana.Domain.Turnstile;
using Hasana.Domain.Templates;
using Hasana.Domain.Views;
using Hasana.Domain.WizardRounds;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.LiveUpdates;

/// <summary>What a saved change of each entity reaches in live updates, or that it reaches nothing.</summary>
internal static class EntityReach
{
    /// <summary>What a change of each entity adds to the reach of its save. An <see cref="ITaskScoped" /> entity without a rule here reaches its task.</summary>
    private static readonly Dictionary<Type, Action<PendingChange, SaveReach>> RULES = new([
        On<AsanaImport>((_, reach) => reach.Items.Add(LiveItem.Import)),
        On<AsanaProject>((_, reach) => reach.Items.Add(LiveItem.Import)),
        On<ImportLoad>((_, reach) => reach.Items.Add(LiveItem.Import)),
        On<RawItem>((_, reach) => reach.Items.Add(LiveItem.Import)),
        On<ProjectMapping>((_, reach) => reach.Items.Add(LiveItem.ImportMapping)),
        On<AsanaPortfolio>((_, reach) => reach.Items.Add(LiveItem.ImportMapping)),
        On<AsanaPortfolioItem>((_, reach) => reach.Items.Add(LiveItem.ImportMapping)),
        On<AsanaGoalTeam>((_, reach) => reach.Items.Add(LiveItem.ImportMapping)),
        On<AsanaUser>((_, reach) => reach.Items.Add(LiveItem.ImportMapping)),
        OnChange<Project>(AddChangedProject),
        On<ProjectMember>((member, reach) => AddProjectAccess(member.ProjectId, reach)),
        On<ProjectActivity>((entry, reach) => reach.Add(LiveItemKind.Project, entry.ProjectId)),
        OnChange<Form>(AddForm),
        On<ProjectRequiredReviewer>((reviewer, reach) => reach.Add(LiveItemKind.Project, reviewer.ProjectId)),
        On<ProjectRole>((role, reach) => reach.Add(LiveItemKind.Project, role.ProjectId)),
        On<Section>((section, reach) => reach.Add(LiveItemKind.Project, section.ProjectId)),
        On<Rule>((rule, reach) => reach.Items.Add(LiveItem.RulesOf(rule.Holder))),
        On<StatusUpdate>(AddStatusUpdate),
        On<StatusUpdateLike>(AddStatusUpdateLike),
        OnChange<StatusUpdateComment>(AddStatusUpdateComment),
        On<Portfolio>((portfolio, reach) => AddPortfolioAccess(portfolio.Id, reach)),
        On<PortfolioMember>((member, reach) => AddPortfolioAccess(member.PortfolioId, reach)),
        On<PortfolioField>((field, reach) => reach.Add(LiveItemKind.Portfolio, field.PortfolioId)),
        On<PortfolioFieldOption>((option, reach) => AddPortfolio(option.PortfolioField, reach)),
        On<PortfolioFieldValue>((value, reach) => AddPortfolio(value.PortfolioField, reach)),
        On<PortfolioItem>(AddPortfolioItem),
        On<Goal>((goal, reach) => AddGoal(goal.Id, reach)),
        On<GoalMember>((member, reach) => AddGoal(member.GoalId, reach)),
        On<GoalConnection>(AddGoalConnection),
        On<GoalStatusUpdate>((update, reach) => AddGoal(update.GoalId, reach)),
        On<GoalStatusUpdateLike>(AddGoalStatusUpdateLike),
        On<GoalValue>((value, reach) => AddCountedGoal(value.GoalId, reach)),
        On<GoalActivity>((entry, reach) => reach.Add(LiveItemKind.Goal, entry.GoalId)),
        On<AccessRequest>(AddAccessRequest),
        On<RecordedDecision>(AddRecordedDecision),
        On<RecordedDecisionChange>((change, reach) => AddDecisionProject(change.Decision, reach)),
        On<RecordedDecisionTask>(AddRecordedDecisionTask),
        On<SupersededDecision>(AddSupersededDecision),
        On<CustomField>(AddCustomField),
        On<CustomFieldOption>(AddCustomFieldOption),
        OnChange<Tag>(AddTag),
        On<ProjectTag>(AddProjectTag),
        On<Draft>((draft, reach) => reach.Add(LiveItemKind.Drafts, draft.AuthorId)),
        On<SavedSearch>((saved, reach) => reach.Add(LiveItemKind.SavedSearches, saved.OwnerId)),
        On<SavedView>(AddSavedView),
        OnChange<Pin>(AddPin),
        On<HomePage>((page, reach) => reach.Add(LiveItemKind.HomePage, page.PersonId)),
        On<PlacedWidget>((widget, reach) => reach.Add(LiveItemKind.HomePage, widget.PersonId)),
        On<PrivateNote>((note, reach) => reach.Add(LiveItemKind.PrivateNotes, note.PersonId)),
        On<DailyRoutineDay>(AddDailyRoutineDay),
        On<TodaysUpdate>((update, reach) => reach.Add(LiveItemKind.DailyRoutine, update.PersonId)),
        On<InboxItem>((item, reach) => reach.Add(LiveItemKind.Inbox, item.RecipientId)),
        On<Attachment>(AddAttachment),
        OnChange<TaskItem>(AddTask),
        On<TaskHome>(AddTaskHome),
        On<Dependency>(AddDependency),
        On<TaskLike>(AddTaskLike),
        On<Appreciation>((appreciation, reach) => reach.LoneItems.Add(new LiveItem(LiveItemKind.Task, appreciation.TaskId))),
        On<CommentLike>(AddCommentLike),
        On<WizardAnswerSet>((set, reach) => reach.LoneItems.Add(new LiveItem(LiveItemKind.Task, set.TaskId))),
        On<WizardAsk>(AddWizardAsk),
        On<TaskTag>((tagged, reach) => AddListedTask(tagged.TaskId, reach)),
        On<TaskFieldValue>((value, reach) => AddListedTask(value.TaskId, reach)),
        On<ExpectedDeliverable>((item, reach) => AddListedTask(item.TaskId, reach)),
        On<TaskFollower>((follower, reach) => AddTaskAndBelow(follower.TaskId, reach)),
        On<SubtaskSection>((section, reach) => AddListedTask(section.TaskId, reach)),
        On<DueDatePause>((pause, reach) => AddListedTask(pause.TaskId, reach)),
        On<MyTaskFold>((fold, reach) => reach.PersonIds.Add(fold.PersonId)),
        On<MyTaskPlace>((place, reach) => reach.PersonIds.Add(place.PersonId)),
        On<MyTaskSection>(AddMyTaskSection),
        On<ReviewReviewer>(AddReviewReviewer),
        OnChange<PullRequest>(AddReadPullRequest),
        OnChange<DeliverableKind>(AddDeliverableKind),
        OnChange<Deliverable>(AddFormerRouting),
        OnChange<DecisionRequest>(AddDecisionRequest),
        OnChange<DecisionRound>(AddFormerRouting),
        OnChange<Team>(AddTeam),
        On<TeamMembership>(AddTeamMembership),
        OnChange<Person>(AddPerson),
        On<PersonPicture>((_, reach) => reach.Items.Add(LiveItem.PersonPictures)),
        OnChange<Organisation>(AddOrganisation),
    ]);

    /// <summary>
    ///     The entities no watched screen shows: when an Appreciation was last told of, sign-in, secrets, setup and agent access, background jobs, Push devices, the connection to Slack, Slack links, ties and Daily checks, what is on its way to them and what people choose to have sent there, the histories of settings and team policies, the
    ///     workings of an import, Project templates, Task templates, the histories of their descriptions, when a person last opened a Report, how much of a task's activity they have seen,
    ///     when one left a team, the dates a Rule started for or led to, the Intakes it led to, what only the choices of a form being filled in show, what limits how often people send a Form, what limits and checks Outside requests, and the uploads being received.
    /// </summary>
    private static readonly HashSet<Type> UNSEEN =
    [
        typeof(AdminSignInLink),
        typeof(AgentAuthorizationCode),
        typeof(AgentClient),
        typeof(AgentConnection),
        typeof(AppreciationNews),
        typeof(AsanaGoal),
        typeof(AsanaGoalConnection),
        typeof(BrandLogo),
        typeof(ChannelMember),
        typeof(CountedSending),
        typeof(DailyCheck),
        typeof(DataProtectionKey),
        typeof(GitHubConnection),
        typeof(GroupMapping),
        typeof(HeldConflict),
        typeof(ImportedDependency),
        typeof(Invite),
        typeof(Job),
        typeof(LastProviderGroups),
        typeof(RuleDateCause),
        typeof(RuleIntakeCause),
        typeof(RuleDateRun),
        typeof(RuleProgress),
        typeof(NoticeDelivery),
        typeof(OpenedReport),
        typeof(OrganisationSettingChange),
        typeof(OutsideDay),
        typeof(UploadInProgress),
        typeof(OutsideSending),
        typeof(PasswordReset),
        typeof(PendingMention),
        typeof(ProjectTemplate),
        typeof(ProjectTemplateField),
        typeof(ProjectTemplateFieldOption),
        typeof(ProjectTemplateMember),
        typeof(ProjectTemplatePart),
        typeof(ProjectTemplatePortfolio),
        typeof(ProjectTemplateRequiredReviewer),
        typeof(ProjectTemplateRole),
        typeof(ProjectTemplateSection),
        typeof(ProjectTemplateTag),
        typeof(ProviderTokenTrade),
        typeof(NoticeChoice),
        typeof(PushDevice),
        typeof(PushKeyPair),
        typeof(RemovedSection),
        typeof(ReviewType),
        typeof(SeenGroup),
        typeof(SignInProvider),
        typeof(SlackConnection),
        typeof(SlackLink),
        typeof(SlackTie),
        typeof(TaskTemplate),
        typeof(TakenSave),
        typeof(TaskTemplateTask),
        typeof(TaskVisit),
        typeof(GoneTeam),
        typeof(TeamDeparture),
        typeof(TeamPolicyChange),
        typeof(TemplateDependency),
        typeof(TemplateDescriptionChange),
        typeof(TemplateExpectedDeliverable),
        typeof(TemplateTaskField),
        typeof(TemplateTaskFollower),
        typeof(TemplateTaskOwnField),
        typeof(TemplateTaskProject),
        typeof(TemplateTaskTag),
        typeof(TurnstileKeys),
        typeof(UsedSum),
        typeof(WrongPasswordCount),
    ];

    /// <summary>The entities whose every change a screen shows is saved with a row that reaches the screen, each with the entity of that row.</summary>
    private static readonly Dictionary<Type, Type> SAVED_WITH_ANOTHER = new()
    {
        [typeof(DecisionOption)] = typeof(DecisionRequest),
        [typeof(DescriptionRevision)] = typeof(TaskActivity),
        [typeof(DraftLink)] = typeof(Draft),
        [typeof(FormCondition)] = typeof(ProjectActivity),
        [typeof(FormNamePart)] = typeof(ProjectActivity),
        [typeof(FormOption)] = typeof(ProjectActivity),
        [typeof(FormQuestion)] = typeof(ProjectActivity),
        [typeof(FormerProjectTag)] = typeof(ProjectTag),
        [typeof(GitHubReview)] = typeof(WorkReview),
        [typeof(GoalDescriptionRevision)] = typeof(GoalActivity),
        [typeof(ImportLoadGoal)] = typeof(ImportLoad),
        [typeof(ImportLoadPortfolio)] = typeof(ImportLoad),
        [typeof(ImportLoadProject)] = typeof(ImportLoad),
        [typeof(ImportReportEntry)] = typeof(ImportLoad),
        [typeof(InboxItemDecisionRound)] = typeof(InboxItem),
        [typeof(InboxItemReviewRound)] = typeof(InboxItem),
        [typeof(Mention)] = typeof(Comment),
        [typeof(MovedTaskPlace)] = typeof(StatusChange),
        [typeof(MovedDependency)] = typeof(MergeChange),
        [typeof(ProgressSnapshot)] = typeof(StatusUpdate),
        [typeof(ProjectDescriptionRevision)] = typeof(ProjectActivity),
        [typeof(RecordedDecisionDecider)] = typeof(RecordedDecisionChange),
        [typeof(ReplacedDescription)] = typeof(InboxItem),
        [typeof(ReviewRound)] = typeof(WorkReview),
        [typeof(ReviewVerdict)] = typeof(WorkReview),
        [typeof(StandingReview)] = typeof(WorkReview),
        [typeof(RuleAction)] = typeof(ProjectActivity),
        [typeof(RuleSeat)] = typeof(Rule),
        [typeof(TaskAncestor)] = typeof(TaskItem),
        [typeof(WizardAnswer)] = typeof(WizardAnswerSet),
        [typeof(WizardAnswersFile)] = typeof(Attachment),
    };

    /// <summary>The entities whose services record what they reach, those written past the change tracker among them.</summary>
    private static readonly HashSet<Type> RECORDED_BY_SERVICE =
    [
        typeof(RuleGoneName),
        typeof(RuleGoneProject),
        typeof(RuleFieldNaming),
        typeof(RuleNaming),
        typeof(RuleRun),
        typeof(RuleRunAction),
        typeof(SectionFold),
        typeof(WeeklyCapacityDefault),
        typeof(WeeklyCapacityOverride),
    ];

    /// <summary>Adds what <paramref name="change" /> reaches to <paramref name="reach" />.</summary>
    public static void Collect(PendingChange change, SaveReach reach)
    {
        if (RULES.TryGetValue(change.Entity.GetType(), out Action<PendingChange, SaveReach>? rule))
            rule(change, reach);
        else if (change.Entity is ITaskScoped scoped)
            reach.Add(LiveItemKind.Task, scoped.TaskId);
    }

    /// <summary>Whether a change of <paramref name="entity" /> has a rule or is stated to reach nothing.</summary>
    public static bool IsStated(Type entity) =>
        HasRule(entity) || UNSEEN.Contains(entity) || RECORDED_BY_SERVICE.Contains(entity) || (SAVED_WITH_ANOTHER.TryGetValue(entity, out Type? saved) && HasRule(saved));

    private static bool HasRule(Type entity) => RULES.ContainsKey(entity) || entity.IsAssignableTo(typeof(ITaskScoped));

    private static KeyValuePair<Type, Action<PendingChange, SaveReach>> On<T>(Action<T, SaveReach> rule) where T : class =>
        OnChange<T>((change, reach) => rule((T)change.Entity, reach));

    private static KeyValuePair<Type, Action<PendingChange, SaveReach>> OnChange<T>(Action<PendingChange, SaveReach> rule) where T : class => new(typeof(T), rule);

    private static void AddMyTaskSection(MyTaskSection section, SaveReach reach)
    {
        reach.PersonIds.Add(section.PersonId);
        reach.Add(LiveItemKind.MyRules, section.PersonId);
    }

    /// <summary>Adds the person's own Daily routine once its day has ended.</summary>
    private static void AddDailyRoutineDay(DailyRoutineDay day, SaveReach reach)
    {
        if (day.Outcome is DailyRoutineOutcome.Finished or DailyRoutineOutcome.Skipped)
            reach.Add(LiveItemKind.DailyRoutine, day.PersonId);
    }

    private static void AddProject(long? projectId, SaveReach reach)
    {
        if (projectId is { } id)
            reach.Add(LiveItemKind.Project, id);
    }

    /// <summary>Adds the project, its tasks' calendars when its name or readers change, and its Forms when they begin or cease to take answers.</summary>
    private static void AddChangedProject(PendingChange change, SaveReach reach)
    {
        Project project = (Project)change.Entity;
        AddListedProject(project.Id, reach);
        if (change.HasChanged(nameof(Project.Name), nameof(Project.Visibility), nameof(Project.TeamId)))
            reach.ResightedProjectIds.Add(project.Id);

        if (change.HasChanged(nameof(Project.CompletedAt), nameof(Project.IsArchived)))
            reach.FinishedOrResumedProjectIds.Add(project.Id);
    }

    private static void AddForm(PendingChange change, SaveReach reach)
    {
        Form form = (Form)change.Entity;
        reach.Add(LiveItemKind.Project, form.ProjectId);
        if (form.IsOffered || change.HasChanged(nameof(Form.IsOffered)))
            reach.OfferingProjectIds.Add(form.ProjectId);
    }

    private static void AddProjectAccess(long projectId, SaveReach reach)
    {
        AddListedProject(projectId, reach);
        reach.ResightedProjectIds.Add(projectId);
    }

    /// <summary>Adds the project and the lists that show it.</summary>
    private static void AddListedProject(long projectId, SaveReach reach)
    {
        reach.Items.Add(LiveItem.ProjectList);
        reach.Add(LiveItemKind.Project, projectId);
        reach.ListedProjectIds.Add(projectId);
    }

    private static void AddStatusUpdate(StatusUpdate update, SaveReach reach)
    {
        reach.Add(LiveItemKind.Project, update.ProjectId);
        reach.ListedProjectIds.Add(update.ProjectId);
    }

    private static void AddStatusUpdateComment(PendingChange change, SaveReach reach)
    {
        StatusUpdateComment comment = (StatusUpdateComment)change.Entity;
        if (change.HasChanged(nameof(StatusUpdateComment.DeletedAt)))
            reach.HiddenOrShownCommentIds.Add(comment.Id);

        if (comment.StatusUpdate is { } update)
            reach.Add(LiveItemKind.Project, update.ProjectId);
    }

    private static void AddStatusUpdateLike(StatusUpdateLike like, SaveReach reach)
    {
        if (like.StatusUpdate is { } update)
            reach.LoneItems.Add(new LiveItem(LiveItemKind.Project, update.ProjectId));
    }

    private static void AddGoalStatusUpdateLike(GoalStatusUpdateLike like, SaveReach reach)
    {
        if (like.StatusUpdate is { } update)
            reach.LoneItems.Add(new LiveItem(LiveItemKind.Goal, update.GoalId));
    }

    private static void AddTaskLike(TaskLike like, SaveReach reach)
    {
        reach.LoneItems.Add(new LiveItem(LiveItemKind.Task, like.TaskId));
        reach.LikedTaskIds.Add(like.TaskId);
    }

    private static void AddCommentLike(CommentLike like, SaveReach reach)
    {
        if (like.Comment is { } comment)
            reach.LoneItems.Add(new LiveItem(LiveItemKind.Task, comment.TaskId));
    }

    /// <summary>Adds the task of a pull request that was read again; any other change of one is saved with its review.</summary>
    private static void AddReadPullRequest(PendingChange change, SaveReach reach)
    {
        if (change.HasChanged(nameof(PullRequest.ReadAt)) && ((PullRequest)change.Entity).Deliverable is { Review: { } review })
            reach.LoneItems.Add(new LiveItem(LiveItemKind.Task, review.TaskId));
    }

    private static void AddPortfolio(PortfolioField? field, SaveReach reach)
    {
        if (field is not null)
            reach.Add(LiveItemKind.Portfolio, field.PortfolioId);
    }

    private static void AddPortfolioAccess(long portfolioId, SaveReach reach)
    {
        reach.Items.Add(LiveItem.PortfolioList);
        reach.Add(LiveItemKind.Portfolio, portfolioId);
        reach.ListingPortfolioIds.Add(portfolioId);
    }

    private static void AddPortfolioItem(PortfolioItem listing, SaveReach reach)
    {
        reach.ShownPortfolioIds.Add(listing.PortfolioId);
        AddProject(listing.ProjectId, reach);
    }

    private static void AddGoal(long goalId, SaveReach reach)
    {
        reach.Items.Add(LiveItem.GoalList);
        AddCountedGoal(goalId, reach);
    }

    /// <summary>Adds the goal and the goals around it, whose progress may count its own.</summary>
    private static void AddCountedGoal(long goalId, SaveReach reach)
    {
        reach.Add(LiveItemKind.Goal, goalId);
        reach.ConnectedGoalIds.Add(goalId);
    }

    private static void AddGoalConnection(GoalConnection connection, SaveReach reach)
    {
        AddCountedGoal(connection.GoalId, reach);
        if (connection.SubgoalId is { } subgoalId)
            reach.Add(LiveItemKind.Goal, subgoalId);

        AddProject(connection.ProjectId, reach);
        if (connection.ProjectId is { } projectId)
            reach.ListedProjectIds.Add(projectId);

        if (connection.PortfolioId is { } portfolioId)
            reach.ShownPortfolioIds.Add(portfolioId);
    }

    private static void AddAccessRequest(AccessRequest request, SaveReach reach)
    {
        if (request.ProjectId is { } projectId)
            reach.ListedProjectIds.Add(projectId);
        else if (request.PortfolioId is { } portfolioId)
            reach.ShownPortfolioIds.Add(portfolioId);
        else if (request.GoalId is { } goalId)
            reach.ConnectedGoalIds.Add(goalId);
    }

    private static void AddRecordedDecision(RecordedDecision decision, SaveReach reach)
    {
        reach.Add(LiveItemKind.Project, decision.ProjectId);
        foreach (RecordedDecisionTask link in decision.Tasks)
            reach.Add(LiveItemKind.Task, link.TaskId);

        foreach (SupersededDecision link in decision.Supersedes)
            AddDecisionRequestTask(link.Request, reach);
    }

    private static void AddRecordedDecisionTask(RecordedDecisionTask link, SaveReach reach)
    {
        reach.Add(LiveItemKind.Task, link.TaskId);
        AddDecisionProject(link.Decision, reach);
    }

    private static void AddSupersededDecision(SupersededDecision link, SaveReach reach)
    {
        AddDecisionProject(link.Decision, reach);
        AddDecisionRequestTask(link.Request, reach);
    }

    private static void AddDecisionProject(RecordedDecision? decision, SaveReach reach)
    {
        if (decision is not null)
            reach.Add(LiveItemKind.Project, decision.ProjectId);
    }

    private static void AddDecisionRequestTask(DecisionRequest? request, SaveReach reach)
    {
        if (request is not null)
            reach.Add(LiveItemKind.Task, request.TaskId);
    }

    private static void AddCustomField(CustomField field, SaveReach reach)
    {
        reach.Add(LiveItemKind.ProjectFields, field.ProjectId);
        reach.IsEveryWorkloadReached |= CustomFieldKindExtensions.SUMMED_KINDS.Contains(field.Kind);
    }

    private static void AddCustomFieldOption(CustomFieldOption option, SaveReach reach)
    {
        if (option.CustomField is { } field)
            reach.Add(LiveItemKind.ProjectFields, field.ProjectId);
    }

    private static void AddTag(PendingChange change, SaveReach reach)
    {
        Tag tag = (Tag)change.Entity;
        AddTagListings(tag, reach);
        if (change.State != EntityState.Added)
            reach.ReshownTagIds.Add(tag.Id);
    }

    private static void AddTagListings(Tag tag, SaveReach reach)
    {
        foreach (ProjectTag listing in tag.Listings)
            reach.Add(LiveItemKind.ProjectTags, listing.ProjectId);
    }

    private static void AddProjectTag(ProjectTag listing, SaveReach reach)
    {
        reach.Add(LiveItemKind.ProjectTags, listing.ProjectId);
        AddTagListings(listing.Tag, reach);
        reach.ReshownTagIds.Add(listing.TagId);
    }

    /// <summary>Adds the page the view is saved for.</summary>
    private static void AddSavedView(SavedView view, SaveReach reach)
    {
        if (view.ProjectId is { } projectId)
            reach.LoneItems.Add(new LiveItem(LiveItemKind.Project, projectId));
        else if (view.TeamId is { } teamId)
            reach.LoneItems.Add(new LiveItem(view.Page == SavedViewPage.TeamCalendar ? LiveItemKind.TeamCalendar : LiveItemKind.Intake, teamId));
        else if (view.OwnerId is { } ownerId)
            reach.LoneItems.Add(new LiveItem(view.Page == SavedViewPage.Inbox ? LiveItemKind.Inbox : LiveItemKind.MyWork, ownerId));
    }

    /// <summary>Adds the person's Pins and, for a project pinned or unpinned, the project and the list, which show whether it is.</summary>
    private static void AddPin(PendingChange change, SaveReach reach)
    {
        Pin pin = (Pin)change.Entity;
        reach.Add(LiveItemKind.Pins, pin.PersonId);
        if (change.State == EntityState.Modified || pin.ProjectId is not { } projectId)
            return;

        reach.Items.Add(LiveItem.ProjectList);
        reach.Add(LiveItemKind.Project, projectId);
    }

    private static void AddAttachment(Attachment file, SaveReach reach)
    {
        if (file is { IsDraft: true, AddedById: { } adderId })
            reach.Add(LiveItemKind.Drafts, adderId);
        else if (file.ProjectId is { } keyResourceOf)
            reach.Add(LiveItemKind.Project, keyResourceOf);
        else if (file.TaskId is { } taskId)
            reach.Add(LiveItemKind.Task, taskId);
        else if (file is { PrivateNoteId: not null, AddedById: { } keeperId })
            reach.Add(LiveItemKind.PrivateNotes, keeperId);
        else if (file.GoalId is { } goalId)
            reach.Add(LiveItemKind.Goal, goalId);

        if (file is { IsTextPicture: true, AddedById: { } writerId })
            reach.Add(LiveItemKind.Drafts, writerId);
    }

    private static void AddTask(PendingChange change, SaveReach reach)
    {
        TaskItem task = (TaskItem)change.Entity;
        AddListedTask(task.Id, reach);
        reach.Add(LiveItemKind.Project, task.ProjectId);
        if (change.HasChanged(nameof(TaskItem.ClosedAt)))
            reach.ClosedAtChangedTaskIds.Add(task.Id);

        if (HasMovedMilestone(change, task))
            reach.MilestoneProjectIds.Add(task.ProjectId);

        if (change.HasChanged(nameof(TaskItem.Name)))
            reach.RenamedTaskIds.Add(task.Id);

        if (change.OriginalPersonId is { } oldAssigneeId)
        {
            reach.PersonIds.Add(oldAssigneeId);
            reach.FormerAssigneeIds.Add(oldAssigneeId);
        }

        if (task.AssigneeTeamId is { } teamId)
            reach.Add(LiveItemKind.Intake, teamId);

        if (change.OriginalTeamId is { } oldTeamId)
            reach.Add(LiveItemKind.Intake, oldTeamId);

        if (task.ParentId is { } parentId)
            AddListedTask(parentId, reach);

        if (change.HasChanged(nameof(TaskItem.AssigneeId), nameof(TaskItem.AssigneeTeamId), nameof(TaskItem.RequesterId)))
            reach.DescendantRoots.Add(task.Id);
    }

    /// <summary>Whether the save changes how many Milestones the task's project owns or reached.</summary>
    private static bool HasMovedMilestone(PendingChange change, TaskItem task) =>
        change.HasChanged(nameof(TaskItem.IsMilestone)) || (task.IsMilestone && (change.State != EntityState.Modified || change.HasChanged(nameof(TaskItem.Status), nameof(TaskItem.DeletedAt))));

    /// <summary>Adds the task and the projects listing it.</summary>
    private static void AddListedTask(long taskId, SaveReach reach)
    {
        reach.Add(LiveItemKind.Task, taskId);
        reach.TaskIds.Add(taskId);
    }

    /// <summary>Adds the task and every task below it.</summary>
    private static void AddTaskAndBelow(long taskId, SaveReach reach)
    {
        reach.Add(LiveItemKind.Task, taskId);
        reach.DescendantRoots.Add(taskId);
    }

    private static void AddTaskHome(TaskHome home, SaveReach reach)
    {
        AddTaskAndBelow(home.TaskId, reach);
        reach.Add(LiveItemKind.Project, home.ProjectId);
    }

    private static void AddDependency(Dependency link, SaveReach reach)
    {
        AddListedTask(link.BlockingTaskId, reach);
        AddListedTask(link.BlockedTaskId, reach);
    }

    private static void AddReviewReviewer(ReviewReviewer reviewer, SaveReach reach)
    {
        reach.PersonIds.Add(reviewer.PersonId);
        if (reviewer.Deliverable is { Review: { } review })
            AddTaskAndBelow(review.TaskId, reach);
        else
            reach.ReviewerDeliverableIds.Add(reviewer.DeliverableId);
    }

    private static void AddWizardAsk(WizardAsk ask, SaveReach reach)
    {
        reach.PersonIds.Add(ask.PersonId);
        AddListedTask(ask.TaskId, reach);
    }

    private static void AddDecisionRequest(PendingChange change, SaveReach reach)
    {
        DecisionRequest request = (DecisionRequest)change.Entity;
        reach.PersonIds.UnionWith(change.FormerStallToldIds);
        AddListedTask(request.TaskId, reach);
        reach.DescendantRoots.Add(request.TaskId);
    }

    private static void AddDeliverableKind(PendingChange change, SaveReach reach)
    {
        if (change.HasChanged(nameof(DeliverableKind.Name), nameof(DeliverableKind.Icon)))
            reach.RestyledKindIds.Add(((DeliverableKind)change.Entity).Id);
    }

    /// <summary>Adds the team, the person asked and those told of a stall until the save, for a deliverable or decision round.</summary>
    private static void AddFormerRouting(PendingChange change, SaveReach reach)
    {
        reach.PersonIds.UnionWith(change.FormerStallToldIds);
        if (change.OriginalTeamId is { } teamId)
            reach.RoutingTeamIds.Add(teamId);

        if (change.OriginalPersonId is { } deciderId)
            reach.PersonIds.Add(deciderId);
    }

    /// <summary>Adds what a changed team seats, the Daily routine's settings when it is deleted, retired or brought back, and the lists that say its name when that changes.</summary>
    private static void AddTeam(PendingChange change, SaveReach reach)
    {
        if (change.State == EntityState.Added)
            return;

        Team team = (Team)change.Entity;
        reach.TeamIds.Add(team.Id);
        reach.ReseatedTeamIds.Add(team.Id);
        if (change.OriginalTeamId is { } oldParentId)
            reach.ReseatedTeamIds.Add(oldParentId);

        if (change.State == EntityState.Deleted || change.HasChanged(nameof(Team.RetiredAt)))
            reach.Items.Add(LiveItem.DailyRoutineSettings);

        if (change.HasChanged(nameof(Team.Name)))
            reach.Items.UnionWith([LiveItem.ProjectList, LiveItem.PortfolioList, LiveItem.GoalList, new LiveItem(LiveItemKind.Intake, team.Id)]);
    }

    private static void AddTeamMembership(TeamMembership membership, SaveReach reach)
    {
        reach.Add(LiveItemKind.DailyRoutine, membership.PersonId);
        reach.TeamIds.Add(membership.TeamId);
        reach.PersonIds.Add(membership.PersonId);
        reach.ReseatedTeamIds.Add(membership.TeamId);
    }

    private static void AddPerson(PendingChange change, SaveReach reach)
    {
        if (change.HasChanged(nameof(Person.IsWorkspaceAdmin)))
            reach.Add(LiveItemKind.DailyRoutine, ((Person)change.Entity).Id);

        if (change.HasChanged(nameof(Person.DeactivatedAt)))
            reach.DeactivationIds.Add(((Person)change.Entity).Id);

        if (change.HasChanged(nameof(Person.HasRemovedPicture)) || change.HasChanged(nameof(Person.PickedPictureSource)))
            reach.Items.Add(LiveItem.PersonPictures);
    }

    private static void AddOrganisation(PendingChange change, SaveReach reach)
    {
        reach.IsEveryIntakeReached |= change.HasChanged(nameof(Organisation.MemberCapacity));
        reach.IsEveryBacklogReached |= change.HasChanged(nameof(Organisation.BacklogCompletionWindowDays));
        if (change.HasChanged(
                nameof(Organisation.IsDailyRoutineOn), nameof(Organisation.DailyRoutineAudience), nameof(Organisation.DailyRoutineTeamIds), nameof(Organisation.DailyRoutineSteps),
                nameof(Organisation.DailyRoutineDeadline), nameof(Organisation.DailyRoutineReminder), nameof(Organisation.DailyRoutineSkipDates),
                nameof(Organisation.ReminderHour), nameof(Organisation.TimeZone), nameof(Organisation.WorkWeek)))
            reach.Items.Add(LiveItem.DailyRoutineSettings);
    }
}
