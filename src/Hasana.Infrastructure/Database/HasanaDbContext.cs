using System.Linq.Expressions;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Activity;
using Hasana.Domain.Agents;
using Hasana.Domain.Attachments;
using Hasana.Domain.Capacity;
using Hasana.Domain.Comments;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.DailyRoutines;
using Hasana.Domain.Drafts;
using Hasana.Domain.Forms;
using Hasana.Domain.GitHub;
using Hasana.Domain.Goals;
using Hasana.Domain.HomePages;
using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Domain.Invites;
using Hasana.Domain.Jobs;
using Hasana.Domain.Localisation;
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
using Hasana.Domain.Templates;
using Hasana.Domain.Turnstile;
using Hasana.Domain.Views;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Filtering;
using Hasana.Infrastructure.Search;
using Hasana.Infrastructure.Sections;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Infrastructure.Database;

internal sealed class HasanaDbContext(DbContextOptions<HasanaDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    private const string TRIGRAM_EXTENSION = "pg_trgm";
    private const string UNACCENT_EXTENSION = "unaccent";

    private static readonly Expression<Func<TaskHome, long>> HOME_TASK_ID_EXPRESSION = home => home.TaskId;
    private static readonly Func<TaskHome, long> HOME_TASK_ID = home => home.TaskId;
    private static readonly Expression<Func<TaskItem, long>> TASK_ID_EXPRESSION = task => task.Id;
    private static readonly Func<TaskItem, long> TASK_ID = task => task.Id;
    private static readonly Func<HasanaDbContext, long, IAsyncEnumerable<StandingRow>> STANDING_OF_PERSON =
        EF.CompileAsyncQuery((HasanaDbContext db, long personId) =>
            from person in db.People.AsNoTracking()
            where person.Id == personId
            from membership in db.TeamMemberships.AsNoTracking().Where(membership => membership.PersonId == personId).DefaultIfEmpty()
            select new StandingRow(person.IsWorkspaceAdmin && person.DeactivatedAt == null, membership.TeamId, membership.Role));
    private static readonly Func<HasanaDbContext, IAsyncEnumerable<TeamNode>> TEAM_NODES =
        EF.CompileAsyncQuery((HasanaDbContext db) => db.Teams.Select(team => new TeamNode(team.Id, team.ParentId)));
    private static readonly Func<HasanaDbContext, CancellationToken, Task<TeamSource>> TEAM_SOURCE =
        EF.CompileAsyncQuery((HasanaDbContext db, CancellationToken cancellationToken) =>
            db.Organisations.Select(organisation => organisation.TeamSource).Single());

    /// <summary>The services of the scope the context is leased to; null in the pool, and for a context made outside a scope.</summary>
    private IServiceProvider? _scope;

    public DbSet<Job> Jobs => Set<Job>();

    public DbSet<AsanaImport> AsanaImports => Set<AsanaImport>();

    public DbSet<AsanaProject> AsanaProjects => Set<AsanaProject>();

    public DbSet<ProjectMapping> ProjectMappings => Set<ProjectMapping>();

    public DbSet<AsanaPortfolio> AsanaPortfolios => Set<AsanaPortfolio>();

    public DbSet<AsanaPortfolioItem> AsanaPortfolioItems => Set<AsanaPortfolioItem>();

    public DbSet<AsanaGoalTeam> AsanaGoalTeams => Set<AsanaGoalTeam>();

    public DbSet<AsanaGoal> AsanaGoals => Set<AsanaGoal>();

    public DbSet<AsanaGoalConnection> AsanaGoalConnections => Set<AsanaGoalConnection>();

    public DbSet<AsanaUser> AsanaUsers => Set<AsanaUser>();

    public DbSet<RawItem> RawItems => Set<RawItem>();

    public DbSet<ImportLoad> ImportLoads => Set<ImportLoad>();

    public DbSet<ImportLoadProject> ImportLoadProjects => Set<ImportLoadProject>();

    public DbSet<ImportLoadPortfolio> ImportLoadPortfolios => Set<ImportLoadPortfolio>();

    public DbSet<ImportLoadGoal> ImportLoadGoals => Set<ImportLoadGoal>();

    public DbSet<ImportReportEntry> ImportReportEntries => Set<ImportReportEntry>();

    public DbSet<ImportedDependency> ImportedDependencies => Set<ImportedDependency>();

    public DbSet<TaskLike> TaskLikes => Set<TaskLike>();

    public DbSet<Appreciation> Appreciations => Set<Appreciation>();

    public DbSet<AppreciationNews> AppreciationNews => Set<AppreciationNews>();

    public DbSet<CommentLike> CommentLikes => Set<CommentLike>();

    public DbSet<Organisation> Organisations => Set<Organisation>();

    public DbSet<BrandLogo> BrandLogos => Set<BrandLogo>();

    public DbSet<OrganisationSettingChange> OrganisationSettingChanges => Set<OrganisationSettingChange>();

    public DbSet<Person> People => Set<Person>();

    public DbSet<PersonPicture> PersonPictures => Set<PersonPicture>();

    public DbSet<Invite> Invites => Set<Invite>();

    public DbSet<PasswordReset> PasswordResets => Set<PasswordReset>();

    public DbSet<SignInProvider> SignInProviders => Set<SignInProvider>();

    public DbSet<AdminSignInLink> AdminSignInLinks => Set<AdminSignInLink>();

    public DbSet<ProviderTokenTrade> ProviderTokenTrades => Set<ProviderTokenTrade>();

    public DbSet<WrongPasswordCount> WrongPasswordCounts => Set<WrongPasswordCount>();

    public DbSet<TakenSave> TakenSaves => Set<TakenSave>();

    public DbSet<Team> Teams => Set<Team>();

    public DbSet<TeamMembership> TeamMemberships => Set<TeamMembership>();

    public DbSet<GoneTeam> GoneTeams => Set<GoneTeam>();

    public DbSet<TeamDeparture> TeamDepartures => Set<TeamDeparture>();

    public DbSet<WeeklyCapacityDefault> WeeklyCapacityDefaults => Set<WeeklyCapacityDefault>();

    public DbSet<WeeklyCapacityOverride> WeeklyCapacityOverrides => Set<WeeklyCapacityOverride>();

    public DbSet<TeamPolicyChange> TeamPolicyChanges => Set<TeamPolicyChange>();

    public DbSet<Project> Projects => Set<Project>();

    public DbSet<ProjectMember> ProjectMembers => Set<ProjectMember>();

    public DbSet<ProjectRequiredReviewer> ProjectRequiredReviewers => Set<ProjectRequiredReviewer>();

    public DbSet<ProjectRole> ProjectRoles => Set<ProjectRole>();

    public DbSet<Pin> Pins => Set<Pin>();

    public DbSet<SectionFold> SectionFolds => Set<SectionFold>();

    public DbSet<OpenedReport> OpenedReports => Set<OpenedReport>();

    public DbSet<HomePage> HomePages => Set<HomePage>();

    public DbSet<PlacedWidget> PlacedWidgets => Set<PlacedWidget>();

    public DbSet<PrivateNote> PrivateNotes => Set<PrivateNote>();

    public DbSet<DailyRoutineDay> DailyRoutineDays => Set<DailyRoutineDay>();

    public DbSet<TodaysUpdate> TodaysUpdates => Set<TodaysUpdate>();

    public DbSet<ProjectTemplate> ProjectTemplates => Set<ProjectTemplate>();

    public DbSet<ProjectTemplateSection> ProjectTemplateSections => Set<ProjectTemplateSection>();

    public DbSet<ProjectTemplateField> ProjectTemplateFields => Set<ProjectTemplateField>();

    public DbSet<ProjectTemplateFieldOption> ProjectTemplateFieldOptions => Set<ProjectTemplateFieldOption>();

    public DbSet<ProjectTemplateRole> ProjectTemplateRoles => Set<ProjectTemplateRole>();

    public DbSet<ProjectTemplateRequiredReviewer> ProjectTemplateRequiredReviewers => Set<ProjectTemplateRequiredReviewer>();

    public DbSet<ProjectTemplatePart> ProjectTemplateParts => Set<ProjectTemplatePart>();

    public DbSet<ProjectTemplateTag> ProjectTemplateTags => Set<ProjectTemplateTag>();

    public DbSet<ProjectTemplateMember> ProjectTemplateMembers => Set<ProjectTemplateMember>();

    public DbSet<ProjectTemplatePortfolio> ProjectTemplatePortfolios => Set<ProjectTemplatePortfolio>();

    public DbSet<TaskTemplate> TaskTemplates => Set<TaskTemplate>();

    public DbSet<TaskTemplateTask> TaskTemplateTasks => Set<TaskTemplateTask>();

    public DbSet<TemplateDependency> TemplateDependencies => Set<TemplateDependency>();

    public DbSet<TemplateTaskField> TemplateTaskFields => Set<TemplateTaskField>();

    public DbSet<TemplateTaskOwnField> TemplateTaskOwnFields => Set<TemplateTaskOwnField>();

    public DbSet<TemplateExpectedDeliverable> TemplateExpectedDeliverables => Set<TemplateExpectedDeliverable>();

    public DbSet<TemplateTaskFollower> TemplateTaskFollowers => Set<TemplateTaskFollower>();

    public DbSet<TemplateTaskProject> TemplateTaskProjects => Set<TemplateTaskProject>();

    public DbSet<TemplateTaskTag> TemplateTaskTags => Set<TemplateTaskTag>();

    public DbSet<Goal> Goals => Set<Goal>();

    public DbSet<GoalActivity> GoalActivities => Set<GoalActivity>();

    public DbSet<GoalMember> GoalMembers => Set<GoalMember>();

    public DbSet<GoalConnection> GoalConnections => Set<GoalConnection>();

    public DbSet<GoalValue> GoalValues => Set<GoalValue>();

    public DbSet<GoalStatusUpdate> GoalStatusUpdates => Set<GoalStatusUpdate>();

    public DbSet<GoalStatusUpdateLike> GoalStatusUpdateLikes => Set<GoalStatusUpdateLike>();

    public DbSet<GoalDescriptionRevision> GoalDescriptionRevisions => Set<GoalDescriptionRevision>();

    public DbSet<Portfolio> Portfolios => Set<Portfolio>();

    public DbSet<PortfolioMember> PortfolioMembers => Set<PortfolioMember>();

    public DbSet<PortfolioItem> PortfolioItems => Set<PortfolioItem>();

    public DbSet<PortfolioField> PortfolioFields => Set<PortfolioField>();

    public DbSet<PortfolioFieldOption> PortfolioFieldOptions => Set<PortfolioFieldOption>();

    public DbSet<PortfolioFieldValue> PortfolioFieldValues => Set<PortfolioFieldValue>();

    public DbSet<AccessRequest> AccessRequests => Set<AccessRequest>();

    public DbSet<StatusUpdate> StatusUpdates => Set<StatusUpdate>();

    public DbSet<StatusUpdateComment> StatusUpdateComments => Set<StatusUpdateComment>();

    public DbSet<StatusUpdateLike> StatusUpdateLikes => Set<StatusUpdateLike>();

    public DbSet<ProjectActivity> ProjectActivities => Set<ProjectActivity>();

    public DbSet<RecordedDecision> RecordedDecisions => Set<RecordedDecision>();

    public DbSet<RecordedDecisionDecider> RecordedDecisionDeciders => Set<RecordedDecisionDecider>();

    public DbSet<RecordedDecisionTask> RecordedDecisionTasks => Set<RecordedDecisionTask>();

    public DbSet<RecordedDecisionChange> RecordedDecisionChanges => Set<RecordedDecisionChange>();

    public DbSet<SupersededDecision> SupersededDecisions => Set<SupersededDecision>();

    public DbSet<ProjectDescriptionRevision> ProjectDescriptionRevisions => Set<ProjectDescriptionRevision>();

    public DbSet<Form> Forms => Set<Form>();

    public DbSet<FormQuestion> FormQuestions => Set<FormQuestion>();

    public DbSet<FormOption> FormOptions => Set<FormOption>();

    public DbSet<FormCondition> FormConditions => Set<FormCondition>();

    public DbSet<FormNamePart> FormNameParts => Set<FormNamePart>();

    public DbSet<OutsideDay> OutsideDays => Set<OutsideDay>();

    public DbSet<OutsideSending> OutsideSendings => Set<OutsideSending>();

    public DbSet<CountedSending> CountedSendings => Set<CountedSending>();

    public DbSet<UsedSum> UsedSums => Set<UsedSum>();

    public DbSet<Rule> Rules => Set<Rule>();

    public DbSet<RuleAction> RuleActions => Set<RuleAction>();

    public DbSet<RuleSeat> RuleSeats => Set<RuleSeat>();

    public DbSet<RuleNaming> RuleNamings => Set<RuleNaming>();

    public DbSet<RuleFieldNaming> RuleFieldNamings => Set<RuleFieldNaming>();

    public DbSet<RuleGoneName> RuleGoneNames => Set<RuleGoneName>();

    public DbSet<RuleGoneProject> RuleGoneProjects => Set<RuleGoneProject>();

    public DbSet<RuleDateCause> RuleDateCauses => Set<RuleDateCause>();

    public DbSet<RuleIntakeCause> RuleIntakeCauses => Set<RuleIntakeCause>();

    public DbSet<RuleDateRun> RuleDateRuns => Set<RuleDateRun>();

    public DbSet<RuleRun> RuleRuns => Set<RuleRun>();

    public DbSet<RuleRunAction> RuleRunActions => Set<RuleRunAction>();

    public DbSet<RuleProgress> RuleProgress => Set<RuleProgress>();

    public DbSet<FilledForm> FilledForms => Set<FilledForm>();

    public DbSet<SavedView> SavedViews => Set<SavedView>();

    public DbSet<Section> Sections => Set<Section>();

    public DbSet<RemovedSection> RemovedSections => Set<RemovedSection>();

    public DbSet<TaskItem> Tasks => Set<TaskItem>();

    public DbSet<MyTaskPlace> MyTaskPlaces => Set<MyTaskPlace>();

    public DbSet<MyTaskSection> MyTaskSections => Set<MyTaskSection>();

    public DbSet<MyTaskFold> MyTaskFolds => Set<MyTaskFold>();

    public DbSet<SavedSearch> SavedSearches => Set<SavedSearch>();

    public DbSet<SubtaskSection> SubtaskSections => Set<SubtaskSection>();

    public DbSet<TaskHome> TaskHomes => Set<TaskHome>();

    public DbSet<TaskAncestor> TaskAncestors => Set<TaskAncestor>();

    public DbSet<RelatedTask> RelatedTasks => Set<RelatedTask>();

    public DbSet<CustomField> CustomFields => Set<CustomField>();

    public DbSet<CustomFieldOption> CustomFieldOptions => Set<CustomFieldOption>();

    public DbSet<TaskFieldValue> TaskFieldValues => Set<TaskFieldValue>();

    public DbSet<Tag> Tags => Set<Tag>();

    public DbSet<TaskTag> TaskTags => Set<TaskTag>();

    public DbSet<ProjectTag> ProjectTags => Set<ProjectTag>();

    public DbSet<FormerProjectTag> FormerProjectTags => Set<FormerProjectTag>();

    public DbSet<TaskFollower> TaskFollowers => Set<TaskFollower>();

    public DbSet<TaskVisit> TaskVisits => Set<TaskVisit>();

    public DbSet<StoppedFollower> StoppedFollowers => Set<StoppedFollower>();

    public DbSet<Dependency> Dependencies => Set<Dependency>();

    public DbSet<HandOff> HandOffs => Set<HandOff>();

    public DbSet<ReviewType> ReviewTypes => Set<ReviewType>();

    public DbSet<DeliverableKind> DeliverableKinds => Set<DeliverableKind>();

    public DbSet<ExpectedDeliverable> ExpectedDeliverables => Set<ExpectedDeliverable>();

    public DbSet<DueDatePause> DueDatePauses => Set<DueDatePause>();

    public DbSet<DateChange> DateChanges => Set<DateChange>();

    public DbSet<AssignmentChange> AssignmentChanges => Set<AssignmentChange>();

    public DbSet<StatusChange> StatusChanges => Set<StatusChange>();

    public DbSet<MergeChange> MergeChanges => Set<MergeChange>();

    public DbSet<HeldConflict> HeldConflicts => Set<HeldConflict>();

    public DbSet<Comment> Comments => Set<Comment>();

    public DbSet<Mention> Mentions => Set<Mention>();

    public DbSet<PendingMention> PendingMentions => Set<PendingMention>();

    public DbSet<Attachment> Attachments => Set<Attachment>();

    public DbSet<UploadInProgress> UploadsInProgress => Set<UploadInProgress>();

    public DbSet<Draft> Drafts => Set<Draft>();

    public DbSet<TaskActivity> TaskActivities => Set<TaskActivity>();

    public DbSet<DescriptionRevision> DescriptionRevisions => Set<DescriptionRevision>();

    public DbSet<TemplateDescriptionChange> TemplateDescriptionChanges => Set<TemplateDescriptionChange>();

    public DbSet<ReplacedDescription> ReplacedDescriptions => Set<ReplacedDescription>();

    public DbSet<InboxItem> InboxItems => Set<InboxItem>();

    public DbSet<PushDevice> PushDevices => Set<PushDevice>();

    public DbSet<NoticeChoice> NoticeChoices => Set<NoticeChoice>();

    public DbSet<SlackConnection> SlackConnections => Set<SlackConnection>();

    public DbSet<SlackLink> SlackLinks => Set<SlackLink>();

    public DbSet<SlackTie> SlackTies => Set<SlackTie>();

    public DbSet<DailyCheck> DailyChecks => Set<DailyCheck>();

    public DbSet<TurnstileKeys> TurnstileKeys => Set<TurnstileKeys>();

    public DbSet<PushKeyPair> PushKeyPairs => Set<PushKeyPair>();

    public DbSet<NoticeDelivery> NoticeDeliveries => Set<NoticeDelivery>();

    public DbSet<InboxItemReviewRound> InboxItemReviewRounds => Set<InboxItemReviewRound>();

    public DbSet<InboxItemDecisionRound> InboxItemDecisionRounds => Set<InboxItemDecisionRound>();

    public DbSet<WorkReview> WorkReviews => Set<WorkReview>();

    public DbSet<Deliverable> Deliverables => Set<Deliverable>();

    public DbSet<ReviewReviewer> ReviewReviewers => Set<ReviewReviewer>();

    public DbSet<GitHubConnection> GitHubConnections => Set<GitHubConnection>();

    public DbSet<PullRequest> PullRequests => Set<PullRequest>();

    public DbSet<GitHubReview> GitHubReviews => Set<GitHubReview>();

    public DbSet<ReviewRound> ReviewRounds => Set<ReviewRound>();

    public DbSet<ReviewVerdict> ReviewVerdicts => Set<ReviewVerdict>();

    public DbSet<DecisionRequest> DecisionRequests => Set<DecisionRequest>();

    public DbSet<RoundAsk> RoundAsks => Set<RoundAsk>();

    public DbSet<DecisionRound> DecisionRounds => Set<DecisionRound>();

    public DbSet<DecisionOption> DecisionOptions => Set<DecisionOption>();

    public DbSet<GroupMapping> GroupMappings => Set<GroupMapping>();

    public DbSet<SeenGroup> SeenGroups => Set<SeenGroup>();

    public DbSet<LastProviderGroups> LastProviderGroups => Set<LastProviderGroups>();

    public DbSet<AgentClient> AgentClients => Set<AgentClient>();

    public DbSet<AgentConnection> AgentConnections => Set<AgentConnection>();

    public DbSet<AgentAuthorizationCode> AgentAuthorizationCodes => Set<AgentAuthorizationCode>();

    public DbSet<WizardAnswerSet> WizardAnswerSets => Set<WizardAnswerSet>();

    public DbSet<WizardAnswer> WizardAnswers => Set<WizardAnswer>();

    public DbSet<WizardAnswersFile> WizardAnswersFiles => Set<WizardAnswersFile>();

    public DbSet<TaskWizardRound> TaskWizardRounds => Set<TaskWizardRound>();

    public DbSet<WizardAsk> WizardAsks => Set<WizardAsk>();

    /// <summary>The keys that seal session cookies.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    /// <summary>The open tasks to reassign: those whose assignee is not in the Assignee team or is deactivated.</summary>
    public IQueryable<TaskItem> TasksToReassign =>
        Tasks.Where(task => task.ClosedAt == null && task.AssigneeId != null && task.AssigneeTeamId != null
                            && (task.Assignee!.DeactivatedAt != null
                                || !TeamMemberships.Any(membership => membership.TeamId == task.AssigneeTeamId && membership.PersonId == task.AssigneeId)));

    /// <summary>The Due date pauses still running.</summary>
    public IQueryable<DueDatePause> OpenDueDatePauses => DueDatePauses.Where(pause => pause.ResumedAt == null);

    /// <summary>The context, leased to the scope of <paramref name="services" /> until it is disposed.</summary>
    public HasanaDbContext LeasedTo(IServiceProvider services)
    {
        _scope = services;
        return this;
    }

    /// <summary>The <typeparamref name="TService" /> of the scope the context is leased to.</summary>
    public TService Scoped<TService>() where TService : notnull =>
        (_scope ?? throw new InvalidOperationException($"HasanaDbContext is leased to no scope, so it has no {typeof(TService).Name}. Resolve the context from a service scope."))
        .GetRequiredService<TService>();

    public override void Dispose()
    {
        _scope = null;
        base.Dispose();
    }

    public override ValueTask DisposeAsync()
    {
        _scope = null;
        return base.DisposeAsync();
    }

    /// <summary>The tasks the project with <paramref name="projectId" /> owns or lists itself.</summary>
    public IQueryable<TaskItem> TasksListedBy(long projectId) =>
        Tasks.Where(task => TaskHomes.Any(home => home.ProjectId == projectId && home.TaskId == task.Id));

    /// <summary>A project's top-level tasks: those <see cref="TasksListedBy" /> gives that are no other task's subtask.</summary>
    public IQueryable<TaskItem> TopLevelTasksOf(long projectId) => TasksListedBy(projectId).Where(task => task.ParentId == null);

    /// <summary>The ids of the tasks the project with <paramref name="projectId" /> lists itself and of every subtask below them.</summary>
    public IQueryable<long> TaskIdsReadThrough(long projectId) => TaskIdsReadThrough(TaskHomes.Where(home => home.ProjectId == projectId));

    /// <summary>The ids of the tasks of <paramref name="homes" /> and of every subtask below them.</summary>
    public IQueryable<long> TaskIdsReadThrough(IQueryable<TaskHome> homes) =>
        homes.Select(home => home.TaskId)
            .Union(TaskAncestors.Where(above => homes.Any(home => home.TaskId == above.AncestorId)).Select(above => above.TaskId));

    /// <summary>The open tasks whose Due date is before <paramref name="today" /> and not paused.</summary>
    public IQueryable<TaskItem> TasksLateOn(DateOnly today) => Tasks.Where(IsLateOn(today));

    /// <summary>Whether a task is open, with a Due date that is before <paramref name="today" /> and not paused.</summary>
    public Expression<Func<TaskItem, bool>> IsLateOn(DateOnly today) =>
        task => task.ClosedAt == null && task.DueDate != null && task.DueDate < today && !OpenDueDatePauses.Any(pause => pause.TaskId == task.Id);

    /// <summary>The open tasks of the person with <paramref name="personId" />, due by <paramref name="today" /> and not paused, that their Today strip lists.</summary>
    public IQueryable<TaskItem> TasksOnTodayStripOf(long personId, DateOnly today) =>
        Tasks.Where(task => task.AssigneeId == personId && task.ClosedAt == null && task.DueDate <= today && !OpenDueDatePauses.Any(pause => pause.TaskId == task.Id));

    /// <summary>Whether setup has run, recording the organisation.</summary>
    public Task<bool> IsSetUpAsync(CancellationToken cancellationToken) => Organisations.AnyAsync(cancellationToken);

    /// <summary>The homes of a task and of every task above it, which together are the projects it lives in.</summary>
    public IQueryable<TaskHome> HomesOf(long taskId)
    {
        IQueryable<long> lineage = TaskAncestors.Where(above => above.TaskId == taskId).Select(above => above.AncestorId)
            .Concat(Tasks.Where(task => task.Id == taskId).Select(task => task.Id));
        return TaskHomes.Where(home => lineage.Contains(home.TaskId));
    }

    /// <summary>The project with <paramref name="projectId" /> and every project, deleted ones too, that lists a task it lists.</summary>
    public IQueryable<long> ProjectsSharingTasksWith(long projectId) =>
        TaskHomes.IgnoreQueryFilters().Where(home => TaskHomes.IgnoreQueryFilters().Any(mine => mine.ProjectId == projectId && mine.TaskId == home.TaskId))
            .Select(home => home.ProjectId).Concat(Projects.IgnoreQueryFilters().Where(project => project.Id == projectId).Select(project => project.Id)).Distinct();

    /// <summary>The sections of a project and the homes of its tasks in them, those of deleted tasks too.</summary>
    public OrderedSections<Section, TaskHome> SectionsOfProject(long projectId) =>
        new(Sections.Where(section => section.ProjectId == projectId), TaskHomes.IgnoreQueryFilters().Where(home => home.ProjectId == projectId), HOME_TASK_ID_EXPRESSION, HOME_TASK_ID);

    /// <summary>The subtask sections of a task and its subtasks in them, deleted ones too.</summary>
    public OrderedSections<SubtaskSection, TaskItem> SectionsOfTask(long taskId) =>
        new(SubtaskSections.Where(section => section.TaskId == taskId), Tasks.IgnoreQueryFilters().Where(task => task.ParentId == taskId), TASK_ID_EXPRESSION, TASK_ID);

    /// <summary>The tags that any of <paramref name="projectIds" /> lists.</summary>
    public IQueryable<Tag> TagsListedBy(IReadOnlyCollection<long> projectIds) =>
        Tags.Where(tag => tag.Listings.Any(listing => projectIds.Contains(listing.ProjectId)));

    /// <summary>Where the workspace's team memberships and roles come from.</summary>
    public Task<TeamSource> ReadTeamSourceAsync(CancellationToken cancellationToken) => TEAM_SOURCE(this, cancellationToken);

    /// <summary>The workspace's team tree as it stands, read once for the steps that share it.</summary>
    public Task<TeamTree> ReadTeamTreeAsync(CancellationToken cancellationToken) =>
        ReadRightsOnceAsync(nameof(TeamTree), async () => new TeamTree(await ReadTeamNodesAsync(cancellationToken)));

    /// <summary>The team tree as the open change leaves it, the moves it has not saved yet included once <see cref="ChangeTracker.DetectChanges" /> has found them.</summary>
    public async Task<TeamTree> ReadChangedTeamTreeAsync(CancellationToken cancellationToken)
    {
        Dictionary<long, TeamNode> nodes = (await ReadTeamNodesAsync(cancellationToken)).ToDictionary(node => node.Id);
        foreach (Team team in ChangeTracker.TrackedEntries<Team>().Where(entry => entry.State == EntityState.Modified).Select(entry => entry.Entity))
            nodes[team.Id] = new TeamNode(team.Id, team.ParentId);

        return new TeamTree(nodes.Values);
    }

    /// <summary>The memberships of the people with <paramref name="personIds" />, as the open change leaves them, what it has not saved yet included once <see cref="ChangeTracker.DetectChanges" /> has found it.</summary>
    public async Task<List<TeamMembership>> ReadMembershipsAsync(IReadOnlyCollection<long> personIds, CancellationToken cancellationToken)
    {
        List<TeamMembership> memberships = await TeamMemberships.Where(membership => personIds.Contains(membership.PersonId)).ToListAsync(cancellationToken);
        memberships.RemoveAll(membership => Entry(membership).State == EntityState.Deleted);
        memberships.AddRange(ChangeTracker.TrackedEntries<TeamMembership>()
            .Where(entry => entry.State == EntityState.Added && personIds.Contains(entry.Entity.PersonId))
            .Select(entry => entry.Entity));
        return memberships;
    }

    /// <summary><paramref name="teamIds" /> and the ids of every team above one of them, read without the rest of the tree.</summary>
    public async Task<long[]> ReadSelfAndAboveAsync(IEnumerable<long> teamIds, CancellationToken cancellationToken)
    {
        long[] ids = teamIds.Distinct().ToArray();
        if (ids.Length == 0)
            return ids;

        List<long> lineage = await Database.SqlQuery<long>($"""
            WITH RECURSIVE lineage(id, parent_id) AS (
                SELECT id, parent_id FROM teams WHERE id = ANY({ids})
                UNION
                SELECT team.id, team.parent_id FROM teams team JOIN lineage ON team.id = lineage.parent_id)
            SELECT id AS "Value" FROM lineage
            """).ToListAsync(cancellationToken);
        return ids.Union(lineage).ToArray();
    }

    /// <summary>Whether <paramref name="personId" /> is an active workspace admin, and their role in each team they belong to, read once for the steps that share it.</summary>
    public Task<WorkspaceStanding> ReadStandingAsync(long personId, CancellationToken cancellationToken) =>
        ReadRightsOnceAsync(personId, () => ReadOwnStandingAsync(personId, cancellationToken));

    /// <summary>The standing of each of the people with <paramref name="personIds" />, by their id, as <see cref="ReadStandingAsync" /> tells one, read afresh in one go.</summary>
    public async Task<IReadOnlyDictionary<long, WorkspaceStanding>> ReadStandingsAsync(IReadOnlyCollection<long> personIds, CancellationToken cancellationToken)
    {
        List<Person> people = await People.AsNoTracking().Where(person => personIds.Contains(person.Id)).ToListAsync(cancellationToken);
        ILookup<long, TeamMembership> memberships = (await TeamMemberships.AsNoTracking().Where(membership => personIds.Contains(membership.PersonId)).ToListAsync(cancellationToken))
            .ToLookup(membership => membership.PersonId);
        return people.ToDictionary(person => person.Id, person => WorkspaceStanding.Of(person, memberships[person.Id]));
    }

    /// <summary>Has the facts that steps share read again.</summary>
    public void ForgetSharedReads()
    {
        if (_scope is not null)
            Scoped<ISharedReads>().Forget();
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<Language>().HaveConversion<LanguageConverter>().HaveMaxLength(LanguageConverter.MAX_LENGTH);
        configurationBuilder.ComplexProperties<QuestionAsker>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension(TRIGRAM_EXTENSION).HasPostgresExtension(UNACCENT_EXTENSION);
        modelBuilder.HasDbFunction(typeof(SearchFunctions).GetMethod(nameof(SearchFunctions.Unaccent))!).HasName(SearchFunctions.UNACCENT_NAME);
        modelBuilder.HasDbFunction(typeof(SearchFunctions).GetMethod(nameof(SearchFunctions.PrefixQuery))!).HasName(SearchFunctions.PREFIX_QUERY_NAME);
        modelBuilder.HasDbFunction(typeof(CalendarFunctions).GetMethod(nameof(CalendarFunctions.WorkingDays))!).HasName(CalendarFunctions.WORKING_DAYS_NAME);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AssemblyMarker).Assembly);
        CollectionValueComparers.Apply(modelBuilder);
    }

    /// <summary>What <see cref="ISharedReads.RightsOnceAsync{T}" /> of the scope the context is leased to answers; leased to none, what <paramref name="read" /> does.</summary>
    private Task<T> ReadRightsOnceAsync<T>(object key, Func<Task<T>> read) => _scope is null ? read() : Scoped<ISharedReads>().RightsOnceAsync(key, read);

    private async Task<WorkspaceStanding> ReadOwnStandingAsync(long personId, CancellationToken cancellationToken)
    {
        bool isWorkspaceAdmin = false;
        Dictionary<long, TeamRole> roles = new();
        await foreach (StandingRow row in STANDING_OF_PERSON(this, personId).WithCancellation(cancellationToken))
        {
            isWorkspaceAdmin = row.IsWorkspaceAdmin;
            if (row.TeamId is { } teamId && row.Role is { } role)
                roles[teamId] = role;
        }

        return new WorkspaceStanding(isWorkspaceAdmin, roles);
    }

    private async Task<List<TeamNode>> ReadTeamNodesAsync(CancellationToken cancellationToken)
    {
        List<TeamNode> nodes = new();
        await foreach (TeamNode node in TEAM_NODES(this).WithCancellation(cancellationToken))
            nodes.Add(node);

        return nodes;
    }

    private sealed record StandingRow(bool IsWorkspaceAdmin, long? TeamId, TeamRole? Role);
}
