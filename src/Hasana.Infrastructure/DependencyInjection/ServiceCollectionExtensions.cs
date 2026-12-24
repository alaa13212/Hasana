using Hasana.Application.AccessRequests;
using Hasana.Application.Capacity;
using Hasana.Application.Filtering;
using Hasana.Application.Decisions;
using Hasana.Application.Deletion;
using Hasana.Application.About;
using Hasana.Application.Attachments;
using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Drafts;
using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.Calendar;
using Hasana.Application.Database;
using Hasana.Application.DependencyInjection;
using Hasana.Application.Email;
using Hasana.Application.Forms;
using Hasana.Application.GitHub;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Invites;
using Hasana.Application.Jobs;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Mentions;
using Hasana.Application.Selections;
using Hasana.Application.Settings;
using Hasana.Application.Likes;
using Hasana.Application.Localisation;
using Hasana.Application.PasswordResets;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Push;
using Hasana.Application.Reports;
using Hasana.Application.Reviews;
using Hasana.Application.Visibility;
using Hasana.Application.People;
using Hasana.Application.Search;
using Hasana.Application.Setup;
using Hasana.Application.Shortcuts;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Teams;
using Hasana.Application.SavedSearches;
using Hasana.Application.Views;
using Hasana.Application.Workload;
using Hasana.Infrastructure.SavedSearches;
using Hasana.Infrastructure.Views;
using Hasana.Infrastructure.Workload;
using Hasana.Application.TeamSources;
using Hasana.Domain.People;
using Hasana.Infrastructure.About;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Capacity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Comments;
using Hasana.Infrastructure.AuthenticatorCodes;
using Hasana.Infrastructure.Calendar;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Deletion;
using Hasana.Infrastructure.Dependencies;
using Hasana.Infrastructure.Drafts;
using Hasana.Infrastructure.Email;
using Hasana.Infrastructure.Forms;
using Hasana.Infrastructure.GitHub;
using Hasana.Application.Goals;
using Hasana.Application.Import;
using Hasana.Infrastructure.Goals;
using Hasana.Application.HomePages;
using Hasana.Infrastructure.HomePages;
using Hasana.Infrastructure.Import;
using Hasana.Infrastructure.Highlighting;
using Hasana.Infrastructure.Inbox;
using Hasana.Application.MyWork;
using Hasana.Infrastructure.Filtering;
using Hasana.Infrastructure.MyWork;
using Hasana.Infrastructure.Intake;
using Hasana.Infrastructure.Invites;
using Hasana.Infrastructure.Jobs;
using Hasana.Infrastructure.Likes;
using Hasana.Infrastructure.LiveUpdates;
using Hasana.Infrastructure.Mentions;
using Hasana.Infrastructure.Organisations;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Selections;
using Hasana.Infrastructure.Settings;
using Hasana.Infrastructure.Shifting;
using Hasana.Infrastructure.Localisation;
using Hasana.Infrastructure.PasswordResets;
using Hasana.Infrastructure.AccessRequests;
using Hasana.Infrastructure.Portfolios;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.ProjectTemplates;
using Hasana.Infrastructure.Push;
using Hasana.Infrastructure.Repeats;
using Hasana.Infrastructure.Reports;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.Visibility;
using Hasana.Infrastructure.RichText;
using Hasana.Domain.Search;
using Hasana.Infrastructure.Search;
using Hasana.Application.Rules;
using Hasana.Infrastructure.Rules;
using Hasana.Infrastructure.Secrets;
using Hasana.Infrastructure.Setup;
using Hasana.Infrastructure.Shortcuts;
using Hasana.Infrastructure.SignIn;
using Hasana.Infrastructure.Agents;
using Hasana.Application.Agents;
using Hasana.Infrastructure.Tasks;
using Hasana.Infrastructure.TaskTemplates;
using Hasana.Infrastructure.Teams;
using Hasana.Infrastructure.TeamSources;
using Hasana.Application.Branding;
using Hasana.Infrastructure.Branding;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Hasana.Infrastructure.DependencyInjection;

public static class ServiceCollectionExtensions
{
    private const string CONNECTION_STRING_NAME = "Hasana";

    /// <summary>The Data Protection application name of every Hasana container.</summary>
    private const string DATA_PROTECTION_APPLICATION = "Hasana";

    /// <summary>
    ///     Registers the database, every Application interface Infrastructure implements, SMTP email, live updates that publish nothing, browser state with no
    ///     browser that a host's own registrations replace and, when <paramref name="shouldRunJobs" /> is set, the job worker.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration, bool shouldRunJobs)
    {
        services.AddDbContext<HasanaDbContext>((provider, options) => HasanaDatabase.Configure(options,
                configuration.GetConnectionString(CONNECTION_STRING_NAME)
                ?? throw new InvalidOperationException($"Set the database connection string in ConnectionStrings__{CONNECTION_STRING_NAME}."))
            .AddInterceptors(DepartureInterceptor.Create(provider), NoticeDeliveryInterceptor.Create(provider), ChangePublishingInterceptor.Create(provider), AccessRequestSettlingInterceptor.Create(provider),
                MyTaskLeavingInterceptor.Create(provider), RuleStartingInterceptor.Create(provider)));
        services.AddDataProtection().SetApplicationName(DATA_PROTECTION_APPLICATION).PersistKeysToDbContext<HasanaDbContext>();
        services.AddScoped<IDatabaseMigrator, DatabaseMigrator>();
        services.AddScoped<IJobQueue, JobQueue>();
        services.AddScoped<IAboutService, AboutService>();
        services.AddScoped<IPasswordHasher<Person>, PasswordHasher<Person>>();
        services.TryAddScoped<ICurrentSession, NoSession>();
        services.TryAddScoped<IPageLanguage, NoPageLanguage>();
        services.AddScoped<ILiveReach, LiveReach>();
        services.AddSingleton<IChangePublisher, NoChangePublisher>();
        services.AddSingleton(UploadCeiling.Read(configuration));
        services.AddScoped<ICurrentPerson, CurrentPerson>();
        services.AddScoped<IChangeActor, ChangeActor>();
        services.AddScoped<IOrganisationSettingsService, OrganisationSettingsService>();
        services.AddScoped<IFormService, FormService>();
        services.AddScoped<IFormTasks, FormTasks>();
        services.AddScoped<IRuleService, RuleService>();
        services.AddScoped<IRuleTriggers, RuleTriggers>();
        services.AddScoped<IRuleRuns, RuleRuns>();
        services.AddScoped<IRuleDates, RuleDates>();
        services.AddJob<RunRules, RunRulesHandler>();
        services.AddScoped<ISetupService, SetupService>();
        services.AddScoped<IOrganisationBrandingService, OrganisationBrandingService>();
        services.AddScoped<IBrandLogoContentService, OrganisationBrandingService>();
        services.AddJob<ReleaseLogoFile, ReleaseLogoFileHandler>();
        services.AddScoped<ISignInService, SignInService>();
        services.AddScoped<IWorkingCalendarService, WorkingCalendarService>();
        services.AddScoped<IPasswordLinkCompletion, PasswordLinkCompletion>();
        services.AddScoped<IInviteService, InviteService>();
        services.AddScoped<IPasswordResetService, PasswordResetService>();
        services.AddScoped<IPersonLanguageService, PersonLanguageService>();
        services.AddScoped<ILetterShortcutService, LetterShortcutService>();
        services.AddSingleton(EmailSettings.Read(configuration));
        services.AddScoped<IEmailSender, SmtpEmailSender>();
        services.AddScoped<IEmailWriter, EmailWriter>();
        services.AddScoped<IEmailBranding, EmailBranding>();
        services.TryAddScoped<IPendingProviderSignIn, NoPendingProviderSignIn>();
        services.AddSingleton<IOrganisationSecrets, OrganisationSecrets>();
        services.AddHttpClient(ProviderClient.HTTP_CLIENT_NAME);
        services.AddScoped<IProviderClient, ProviderClient>();
        services.AddScoped<IProviderConnections, ProviderConnections>();
        services.AddScoped<IProviderSignIns, ProviderSignIns>();
        services.AddScoped<ISessionRechecks, SessionRechecks>();
        services.AddScoped<IPersonService, PersonService>();
        services.AddScoped<ISearchService, SearchService>();
        services.AddScoped<ISearchSuggester, SearchSuggester>();
        services.AddScoped<ISearchNamer, SearchNamer>();
        services.AddScoped<IAdminSignInLinkService, AdminSignInLinkService>();
        services.AddScoped<ISignInProviderService, SignInProviderService>();
        services.AddScoped<IAuthenticatorCodeChecks, AuthenticatorCodeChecks>();
        services.AddScoped<IAuthenticatorCodeService, AuthenticatorCodeService>();
        services.AddScoped<IAuthenticatorCodeGate, AuthenticatorCodeGateCheck>();
        services.AddScoped<ITeamRights, TeamRightsService>();
        services.AddScoped<IVisibility, VisibilityService>();
        services.AddScoped<ITeamService, TeamService>();
        services.AddScoped<IWeeklyCapacityService, WeeklyCapacityService>();
        services.AddScoped<IWorkloadService, WorkloadService>();
        services.AddScoped<IWorkloadMoveService, WorkloadMoveService>();
        services.AddScoped<IWorkloadAccess, WorkloadAccess>();
        services.AddScoped<IReportService, ReportService>();
        services.AddScoped<IReportListService, ReportListService>();
        services.AddScoped<IOpenedReports, OpenedReports>();
        services.AddScoped<ICycleTimeReader, CycleTimeReader>();
        services.AddScoped<ITaskHands, TaskHands>();
        services.AddScoped<INewTasks, NewTasks>();
        services.AddScoped<INewTaskMentions, NewTaskMentions>();
        services.AddScoped<ITaskStatuses, TaskStatuses>();
        services.AddScoped<ITriageGate, TriageGate>();
        services.AddScoped<IMemberLoadReader, MemberLoadReader>();
        services.AddScoped<IIntakeService, IntakeService>();
        services.AddScoped<ISavedViewService, SavedViewService>();
        services.AddScoped<ISavedSearchService, SavedSearchService>();
        services.AddScoped<IStaleConditions, StaleConditions>();
        services.AddScoped<IProjectAccess, ProjectAccess>();
        services.AddScoped<IProjectListHomes, ProjectListHomesReader>();
        services.AddScoped<IProjectDependencyLines, ProjectDependencyLines>();
        services.AddScoped<IProjectSubtasks, ProjectSubtasks>();
        services.AddScoped<IProjectService, ProjectService>();
        services.AddScoped<IProjectOwners, ProjectOwners>();
        services.AddScoped<IProjectTemplateService, ProjectTemplateService>();
        services.AddScoped<ITemplateProjects, TemplateProjects>();
        services.AddScoped<ITaskTemplateService, TaskTemplateService>();
        services.AddScoped<ITaskTemplateAccess, TaskTemplateAccess>();
        services.AddScoped<ITemplateOffers, TemplateOffers>();
        services.AddScoped<ITemplateReading, TemplateReading>();
        services.AddScoped<ITemplateSaving, TemplateSaving>();
        services.AddScoped<ITemplateTasks, TemplateTasks>();
        services.AddScoped<ITemplateCopies, TemplateCopies>();
        services.AddScoped<ITasksAsTemplates, TasksAsTemplates>();
        services.AddScoped<IProjectHeadlines, ProjectHeadlines>();
        services.AddScoped<IGoalService, GoalService>();
        services.AddScoped<IGoalConnectionService, GoalConnectionService>();
        services.AddScoped<IGoalProgressService, GoalProgressService>();
        services.AddScoped<IGoalAccess, GoalAccess>();
        services.AddScoped<IGoalActivityReader, GoalActivityReader>();
        services.AddScoped<IGoalActivityLog, GoalActivityLog>();
        services.AddScoped<IDepartedGoalOwners, DepartedGoalOwners>();
        services.AddScoped<IPortfolioService, PortfolioService>();
        services.AddScoped<IPortfolioAccess, PortfolioAccess>();
        services.AddScoped<IAccessRequestService, AccessRequestService>();
        services.AddScoped<IAccessRequestSettling, AccessRequestSettling>();
        services.AddScoped<IItemMembers, ItemMembers>();
        services.AddScoped<IPortfolioTree, PortfolioTree>();
        services.AddScoped<IPortfolioProjectReader, PortfolioProjectReader>();
        services.AddScoped<IPortfolioFieldService, PortfolioFieldService>();
        services.AddScoped<IPortfolioFieldReader, PortfolioFieldReader>();
        services.AddScoped<IBacklogHealthReader, BacklogHealthReader>();
        services.AddScoped<IProjectDecisionsReader, ProjectDecisionsReader>();
        services.AddScoped<IProjectDecisionsService, ProjectDecisionsService>();
        services.AddScoped<IRecordedDecisionService, RecordedDecisionService>();
        services.AddScoped<IRecordedDecisionLog, RecordedDecisionLog>();
        services.AddScoped<IRecordedDecisionTasks, RecordedDecisionTasks>();
        services.AddScoped<ISupersededDecisions, SupersededDecisions>();
        services.AddScoped<ISupersedingNotices, SupersedingNotices>();
        services.AddScoped<ISupersededDecisionNames, SupersededDecisionNames>();
        services.AddScoped<IProjectOverviewService, ProjectOverviewService>();
        services.AddScoped<IProjectRoleService, ProjectRoleService>();
        services.AddScoped<IStatusUpdateService, StatusUpdateService>();
        services.AddScoped<IStatusUpdateCommentService, StatusUpdateCommentService>();
        services.AddScoped<IProjectReaders, ProjectReaders>();
        services.AddScoped<IUnreadableRoles, UnreadableRoles>();
        services.AddScoped<IProjectActivityLog, ProjectActivityLog>();
        services.AddScoped<IProjectCompletion, ProjectCompletion>();
        services.AddScoped<IPastTargetFinishes, PastTargetFinishes>();
        services.AddScoped<IMilestoneNews, MilestoneNews>();
        services.AddScoped<IMilestoneReader, MilestoneReader>();
        services.AddScoped<IStatusOwings, StatusOwings>();
        services.AddScoped<IProjectDescriptionHistory, ProjectDescriptionHistory>();
        services.AddScoped<ITaskAccess, TaskAccess>();
        services.AddScoped<IWorkChanges, WorkChanges>();
        services.AddScoped<ICommentWriter, CommentWriter>();
        services.AddScoped<IDraftClearing, DraftClearing>();
        services.AddScoped<IDraftService, DraftService>();
        services.AddScoped<ITaskFacets, TaskFacets>();
        services.AddScoped<ITaskRows, TaskRows>();
        services.AddScoped<ITaskReviews, TaskReviews>();
        services.AddScoped<IReviewTypes, ReviewTypes>();
        services.AddScoped<IDeliverableKinds, DeliverableKinds>();
        services.AddScoped<IReviewService, ReviewService>();
        services.AddScoped<ITaskReviewers, TaskReviewers>();
        services.AddScoped<IReviewFollowUp, ReviewFollowUp>();
        services.AddScoped<IRepeatCopies, RepeatCopies>();
        services.AddScoped<IDecisionRequestService, DecisionRequestService>();
        services.AddScoped<IActivityLog, ActivityLog>();
        services.AddScoped<IDescriptionHistory, DescriptionHistory>();
        services.AddScoped<ITaskService, TaskService>();
        services.AddScoped<ITaskDateService, TaskDateService>();
        services.AddScoped<ITaskUndoPart, AssignmentChangeUndoPart>();
        services.AddScoped<ITaskUndoPart, DateChangeUndoPart>();
        services.AddScoped<ITaskUndoPart, StatusChangeUndoPart>();
        services.AddScoped<ITaskUndoService, TaskUndoService>();
        services.AddScoped<ITaskUndoCoordinator, TaskUndoService>();
        services.AddJob<TaskUndoExpiry, TaskUndoExpiryHandler>();
        services.AddScoped<ITaskHomeService, TaskHomeService>();
        services.AddScoped<IDependencyService, DependencyService>();
        services.AddScoped<IDependencyLinks, DependencyLinks>();
        services.AddScoped<IDependencyEdits, DependencyEdits>();
        services.AddScoped<IDateShifts, DateShifts>();
        services.AddScoped<IDateChangeRecorder, DateChangeRecorder>();
        services.AddScoped<IDueDateMoves, DueDateMoves>();
        services.AddScoped<IDependencyConflicts, DependencyConflicts>();
        services.AddScoped<ITaskOwnership, TaskOwnership>();
        services.AddScoped<ICustomFieldService, CustomFieldService>();
        services.AddScoped<ISubtaskSectionService, SubtaskSectionService>();
        services.AddScoped<ITagService, TagService>();
        services.AddScoped<IFollowerService, FollowerService>();
        services.AddScoped<ITaskTagging, TaskTagging>();
        services.AddScoped<ITaskFollowing, TaskFollowing>();
        services.AddScoped<ISelectionReader, SelectionReader>();
        services.AddScoped<ISelectionService, SelectionService>();
        services.AddScoped<IRelatedTaskService, RelatedTaskService>();
        services.AddScoped<IRelatedTaskLinks, RelatedTaskLinks>();
        services.AddScoped<IRelatedTaskViews, RelatedTaskViews>();
        services.AddScoped<IMentionFollowing, MentionFollowing>();
        services.AddScoped<IMentionRelating, MentionRelating>();
        services.AddScoped<IMentionService, MentionService>();
        services.AddScoped<ICommentService, CommentService>();
        services.AddScoped<ILikeService, LikeService>();
        services.AddScoped<IGivenLikes, GivenLikes>();
        services.AddScoped<IQuestionAnswers, QuestionAnswers>();
        services.AddScoped<ITaskActivityService, TaskActivityService>();
        services.AddScoped<INoticeWriter, NoticeWriter>();
        AddPush(services, configuration);
        services.AddScoped<IGatheredNotices, GatheredNotices>();
        services.AddScoped<INoticeProducer, NoticeProducer>();
        services.AddScoped<IInboxStandingReader, InboxStandingReader>();
        services.AddScoped<IInboxItemReader, InboxItemReader>();
        services.AddScoped<IInboxService, InboxService>();
        services.AddSingleton<IMarkdownText, MarkdownText>();
        services.AddJob<SnoozeEnd, SnoozeEndHandler>();
        services.AddScoped<IMyTaskPlaces, MyTaskPlaces>();
        services.AddScoped<IMyTaskLeavings, MyTaskLeavings>();
        services.AddScoped<IMyTaskWaits, MyTaskWaits>();
        services.AddScoped<IOwedAnswers, OwedAnswers>();
        services.AddScoped<IMyWorkService, MyWorkService>();
        services.AddJob<MyTaskSectionExpiry, MyTaskSectionExpiryHandler>();
        services.AddScoped<IHomePageService, HomePageService>();
        services.AddScoped<IComputedFilters, ComputedFilters>();
        services.AddScoped<IFieldFilters, FieldFilters>();
        services.AddScoped<ITaskFiltering, TaskFiltering>();
        services.AddScoped<IProjectFiltering, ProjectFiltering>();
        services.AddScoped<IFilterRuns, FilterRuns>();
        services.AddScoped<ITaskFilterService, TaskFilterService>();
        services.AddSingleton<ITextWorkshop, TextWorkshop>();
        services.AddSingleton<Func<ICodeHighlighter>>(() => new CodeHighlighter());
        services.AddSingleton<ICodeHighlighters, CodeHighlighters>();
        services.AddSingleton<ICodeColours, CodeColours>();
        services.AddScoped<IRichText, RichTextService>();
        AddAttachmentStorage(services, configuration);
        services.AddScoped<IAttachmentService, AttachmentService>();
        services.AddScoped<IAttachmentContentService, AttachmentService>();
        services.AddScoped<IAttachmentTextService, AttachmentTextService>();
        services.AddJob<ReleaseAttachmentContent, ReleaseAttachmentContentHandler>();
        services.AddSingleton(MalwareScanSettings.Read(configuration));
        services.AddSingleton<IMalwareScanner, ClamAvScanner>();
        services.AddJob<ScanAttachment, ScanAttachmentHandler>();
        services.AddScoped<IDeletionRights, DeletionRights>();
        services.AddScoped<IDeletedContainers, DeletedContainers>();
        services.AddScoped<ITaskRemoval, TaskRemoval>();
        services.AddScoped<IDeletedKindHandler, ProjectDeletions>();
        services.AddScoped<IDeletedKindHandler, TaskDeletions>();
        services.AddScoped<IDeletedKindHandler, AttachmentDeletions>();
        services.AddScoped<IDeletedKindHandler, CommentDeletions>();
        services.AddScoped<IDeletedKindHandler, StatusUpdateCommentDeletions>();
        services.AddScoped<IDeletedKinds, DeletedKinds>();
        services.AddScoped<IPurges, Purges>();
        services.AddScoped<IDeletionService, DeletionService>();
        services.AddScoped<IGroupMemberships, GroupMemberships>();
        services.AddScoped<IDepartedOwners, DepartedOwners>();
        services.AddScoped<ITeamSourceService, TeamSourceService>();
        AddGitHub(services);
        AddAsanaImport(services);
        AddAgents(services);
        if (!shouldRunJobs)
            return services;

        services.AddScoped<IJobLeases, JobLeases>();
        services.AddHostedService<JobWorker>();
        services.AddHostedService<NoticeDeliveryWorker>();
        services.AddHostedService<TriageReminderWorker>();
        services.AddHostedService<ReviewReminderWorker>();
        services.AddHostedService<StatusCadenceWorker>();
        services.AddHostedService<PastTargetFinishWorker>();
        services.AddHostedService<LateMilestoneWorker>();
        services.AddHostedService<RuleDateWorker>();
        services.AddHostedService<PurgeWorker>();
        services.AddHostedService<PullRequestPollWorker>();
        return services;
    }

    private static void AddAttachmentStorage(IServiceCollection services, IConfiguration configuration)
    {
        switch (AttachmentStorageSettings.ReadKind(configuration))
        {
            case AttachmentStorageKind.S3:
                services.AddSingleton(S3StorageSettings.Read(configuration));
                services.AddSingleton<IAttachmentStorage, S3AttachmentStorage>();
                services.AddHostedService<AttachmentStorageCheck>();
                return;
            case AttachmentStorageKind.AzureBlob:
                services.AddSingleton(AzureBlobStorageSettings.Read(configuration));
                services.AddSingleton<IAttachmentStorage, AzureBlobAttachmentStorage>();
                services.AddHostedService<AttachmentStorageCheck>();
                return;
            default:
                services.AddSingleton(AttachmentStorageSettings.Read(configuration));
                services.AddSingleton<IAttachmentStorage, LocalAttachmentStorage>();
                return;
        }
    }

    private static void AddPush(IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddScoped<ICurrentBrowser, NoBrowser>();
        services.AddSingleton<IConfiguredAddress, ConfiguredAddress>();
        services.AddSingleton(PushHosts.Read(configuration));
        services.AddHttpClient(PushSender.HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }).RemoveAllLoggers();
        services.AddScoped<IPushKeys, PushKeys>();
        services.AddScoped<IPushHere, PushHere>();
        services.AddScoped<IPushDeviceService, PushDeviceService>();
        services.AddScoped<IPushMessages, PushMessages>();
        services.AddScoped<IPushSender, PushSender>();
        services.AddScoped<INoticeDeliveries, NoticeDeliveries>();
        services.AddScoped<INoticeChannel, PushNoticeChannel>();
    }

    private static void AddGitHub(IServiceCollection services)
    {
        services.TryAddScoped<IHasanaAddress, NoHasanaAddress>();
        services.AddHttpClient(GitHubClient.HTTP_CLIENT_NAME);
        services.AddScoped<IGitHubClient, GitHubClient>();
        services.AddScoped<IGitHubService, GitHubService>();
        services.AddScoped<IPullRequests, PullRequests>();
        services.AddScoped<IGitHubWebhooks, GitHubWebhooks>();
        services.AddJob<PullRequestRefresh, PullRequestRefreshHandler>();
    }

    private static void AddAsanaImport(IServiceCollection services)
    {
        services.AddHttpClient(AsanaClient.HTTP_CLIENT_NAME);
        services.AddScoped<IAsanaClient, AsanaClient>();
        services.AddScoped<IRawCrawlItems, RawCrawlItems>();
        services.AddScoped<IAsanaImportService, AsanaImportService>();
        services.AddScoped<IAsanaMappingService, AsanaMappingService>();
        services.AddScoped<IMappingSigners, MappingSigners>();
        services.AddScoped<IMappingNotices, MappingNotices>();
        services.AddScoped<IMappingRows, MappingRows>();
        services.AddScoped<IPortfolioRows, PortfolioRows>();
        services.AddScoped<IRawCrawlDownloadService, RawCrawlDownloadService>();
        services.AddJob<CrawlSlice, CrawlSliceHandler>();
        services.AddScoped<IImportLoadService, ImportLoadService>();
        services.AddScoped<IImportedWork, ImportedWork>();
        services.AddScoped<IImportProgress, ImportProgress>();
        services.AddScoped<IImportPeople, ImportPeople>();
        services.AddScoped<IImportTags, ImportTags>();
        services.AddScoped<IImportFiles, ImportFiles>();
        services.AddScoped<IImportTasks, ImportTasks>();
        services.AddScoped<IImportStatusUpdates, ImportStatusUpdates>();
        services.AddScoped<IRawCrawl, RawCrawl>();
        services.AddScoped<IProjectLoader, ProjectLoader>();
        services.AddScoped<IPortfolioLoader, PortfolioLoader>();
        services.AddScoped<IImportMilestones, ImportMilestones>();
        services.AddScoped<IImportDependencies, ImportDependencies>();
        services.AddScoped<IImportLinks, ImportLinks>();
        services.AddJob<ImportSlice, ImportSliceHandler>();
        services.AddJob<ReleaseRawCrawlContent, ReleaseRawCrawlContentHandler>();
    }

    private static void AddAgents(IServiceCollection services)
    {
        services.TryAddScoped<IHasanaAddress, NoHasanaAddress>();
        services.AddSingleton<IHostResolver, DnsHostResolver>();
        services.AddHttpClient(ClientMetadataReader.HTTP_CLIENT_NAME)
            .ConfigurePrimaryHttpMessageHandler(provider => ClientMetadataReader.CreateHandler(provider.GetRequiredService<IHostResolver>()));
        services.AddScoped<IClientMetadataReader, ClientMetadataReader>();
        services.AddScoped<IAgentClients, AgentClients>();
        services.AddScoped<IAgentApprovals, AgentApprovals>();
        services.AddScoped<IAgentConsentService, AgentConsentService>();
        services.AddScoped<IAgentConnectionService, AgentConnectionService>();
        services.AddScoped<IAgentTokenService, AgentTokenService>();
        services.AddScoped<IAgentProfileService, AgentProfileService>();
        services.AddScoped<IAgentReader, AgentReader>();
        services.AddScoped<IAgentProjectTasks, AgentProjectTasks>();
        services.AddScoped<IAgentWriter, AgentWriter>();
        services.AddScoped<IAgentAttachments, AgentAttachments>();
    }
}
