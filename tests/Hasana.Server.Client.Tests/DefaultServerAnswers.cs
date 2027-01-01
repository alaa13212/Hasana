using System.Text.Json;
using Hasana.Application.Pins;
using Hasana.Application.About;
using Hasana.Application.AccessRequests;
using Hasana.Application.Activity;
using Hasana.Application.ActivityGrids;
using Hasana.Application.Agents;
using Hasana.Application.Appreciations;
using Hasana.Application.Attachments;
using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.Branding;
using Hasana.Application.Calendar;
using Hasana.Application.Capacity;
using Hasana.Application.Comments;
using Hasana.Application.DailyRoutines;
using Hasana.Application.Decisions;
using Hasana.Application.Deletion;
using Hasana.Application.DeviceCopies;
using Hasana.Application.Drafts;
using Hasana.Application.Filtering;
using Hasana.Application.Forms;
using Hasana.Application.Goals;
using Hasana.Application.HomePages;
using Hasana.Application.Import;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Invites;
using Hasana.Application.Likes;
using Hasana.Application.Localisation;
using Hasana.Application.Mentions;
using Hasana.Application.MyWork;
using Hasana.Application.Palette;
using Hasana.Application.PasswordChanges;
using Hasana.Application.PasswordResets;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.PrivateNotes;
using Hasana.Application.Projects;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Push;
using Hasana.Application.Refusals;
using Hasana.Application.Reports;
using Hasana.Application.Reviews;
using Hasana.Application.Rules;
using Hasana.Application.SavedSearches;
using Hasana.Application.Search;
using Hasana.Application.Sections;
using Hasana.Application.Selections;
using Hasana.Application.Settings;
using Hasana.Application.Setup;
using Hasana.Application.Shortcuts;
using Hasana.Application.SignIn;
using Hasana.Application.DailyChecks;
using Hasana.Application.Slack;
using Hasana.Application.TaskCalendars;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Teams;
using Hasana.Application.TeamSources;
using Hasana.Application.Turnstile;
using Hasana.Application.Views;
using Hasana.Application.WizardRounds;
using Hasana.Domain.Activity;
using Hasana.Domain.Agents;
using Hasana.Domain.Attachments;
using Hasana.Domain.Calendar;
using Hasana.Domain.Capacity;
using Hasana.Domain.Goals;
using Hasana.Domain.HomePages;
using Hasana.Domain.Inbox;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Turnstile;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

/// <summary>The shared sample data and default server answers used by every screen test.</summary>
internal static class DefaultServerAnswers
{
    public const long LAUNCH = 1;
    public const long IDEAS = 2;
    public const long SETUP_TASK = 21;
    public const long REVIEW_TASK = 22;
    private const long SHIPPED_TASK = 23;
    private const long DROPPED_TASK = 24;
    public const long GROWTH = 81;
    public const long RENDERS = 82;
    public const long SECTION = 31;
    private const long SKELETON_TASK = 41;

    public const long ART = 1;
    public const long CHARACTERS = 2;
    public const long RIGGING = 3;
    public const long ENGINEERING = 4;

    public const long ROADMAP = 51;

    public const long SIZE_LIMIT = 10 * 1024 * 1024;
    public const string MCP_ADDRESS = "https://hasana.alnoor.example/mcp";
    public const string TOKEN = "secret-token";
    public const string PROVIDER_ADDRESS = "https://login.alnoor.example/authorize?state=abc";

    /// <summary>What the link of the search saved last names it by.</summary>
    public static readonly Guid MADE_SEARCH_KEY = new("0b0e8a55-93c5-4f0e-8a7e-6c1f2f5f0a60");

    public static readonly DateTimeOffset POSTED = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
    public static readonly DateTimeOffset CONNECTED = POSTED;

    public static readonly SignedInPerson ADMIN = new(1, "هدى الحربي", true, HasLetterShortcuts: true);
    private static readonly TeamRights ADMIN_RIGHTS = new(null, TeamRight.ManageMembers | TeamRight.CreateSubTeam | TeamRight.Move);

    public static readonly PersonSummary HUDA = new(10, "هدى الحربي", "huda@alnoor.example");
    public static readonly PersonSummary SAAD = new(11, "Saad Al-Qahtani", "saad@alnoor.example");
    public static readonly PersonSummary MONA = new(12, "منى السعود", "mona@alnoor.example");
    public static readonly PersonSummary SARA = new(11, "Sara Nasser", "sara@alnoor.example");
    public static readonly PersonSummary OMAR = new(12, "Omar Salem", "omar@alnoor.example");

    private static readonly PersonSummary HUDA_AL_HARBI = new(7, "هدى الحربي", "huda@alnoor.example");
    private static readonly PersonSummary HUDA_KARIM = new(7, "Huda Karim", "huda@alnoor.example");
    private static readonly PersonSummary MONA_AL_SAUD = new(8, "Mona Al-Saud", "mona@alnoor.example");

    public static readonly InviteDetails INVITE_DETAILS = new("استوديو النور", "عمر حداد", "omar@alnoor.example", false);
    public static readonly AuthenticatorSetup AUTHENTICATOR_SETUP = new("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", "otpauth://totp/Al-Noor:omar%40alnoor.example?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", new QrCode(2, "M0 0h1v1h-1zM1 1h1v1h-1z"));
    public static readonly ConsentView CONSENT = new("Desk helper", null, "http://127.0.0.1:5000/callback", true, "Al-Noor Studio", 1, "هدى الحربي");

    public static readonly AgentConnectionView CONNECTION = new(
        4, 9, "Desk helper", "https://desk.example/callback", CONNECTED, CONNECTED.AddHours(1),
        AgentAccess.ReadOnly, new PersonSummary(7, "سارة", "sara@alnoor.example"));

    public static readonly IReadOnlyList<ProjectSummary> PROJECTS =
    [
        new ProjectSummary(IDEAS, "أفكار", ProjectKind.Backlog, ItemVisibility.Public, ART, "Art"),
        new ProjectSummary(LAUNCH, "Launch", ProjectKind.Delivery, ItemVisibility.Public, CHARACTERS, "الشخصيات"),
    ];

    public static readonly ProjectDetail LAUNCH_DETAIL = new(
        LAUNCH, "Launch", ProjectKind.Delivery, ItemVisibility.Public, CHARACTERS, "الشخصيات", true, TaskFilter.All, 14, null,
        [
            new SectionView(null, null, [new TaskRow(SETUP_TASK, "Set up the rig", WorkStatus.InProgress, 2)]),
            new SectionView(SECTION, "Polish", [new TaskRow(REVIEW_TASK, "Review shots", WorkStatus.ToDo, 0)]),
        ]);

    public static readonly ProjectOverview LAUNCH_OVERVIEW = new(true, "Ship **launch**", "<p>Ship <strong>launch</strong></p>", null, new OverviewCounts(2, 3, 1, 4), [], false);

    public static readonly ProjectHeadline LAUNCH_HEADLINE = new(ProjectKind.Delivery, false, 10, 4, new ProjectStatusReadout(StatusUpdateValue.AtRisk), new DateOnly(2026, 12, 1), true, null);
    public static readonly ProjectHeadline IDEAS_HEADLINE = new(ProjectKind.Backlog, false, 9, 2, default, null, false, new BacklogHealth(7, new OldestOpenTask(40, 31, "Fix the roof"), 3, 14));

    public static readonly IReadOnlyList<PortfolioSummary> PORTFOLIOS =
    [
        new PortfolioSummary(ROADMAP, "خارطة الطريق", ItemVisibility.Public, ART, "Art"),
        new PortfolioSummary(52, "Hiring", ItemVisibility.Private, ENGINEERING, "Engineering"),
    ];

    public static readonly GoalCalendar GOAL_CALENDAR = new(new DateOnly(2026, 12, 8), 1);

    public static readonly GoalPeriod THIRD_QUARTER = GOAL_CALENDAR.Year.PeriodOf(GoalPeriodKind.Quarter, 3);
    public static readonly GoalPeriod NEXT_YEAR = GOAL_CALENDAR.Year.Plus(1).PeriodOf(GoalPeriodKind.Year, 1);

    public static readonly IReadOnlyList<GoalSummary> GOALS =
    [
        new GoalSummary(GROWTH, "النمو في الخليج", null, null, HUDA, THIRD_QUARTER, true, ItemVisibility.Public),
        new GoalSummary(RENDERS, "Faster renders", ART, "Art", null, NEXT_YEAR, false, ItemVisibility.Public),
    ];

    public static readonly GoalDetail GROWTH_DETAIL = new(GROWTH, "النمو في الخليج", null, null, HUDA, THIRD_QUARTER, true, true, "Open in *Dubai*", "<p>Open in <em>Dubai</em></p>",
        [new GoalActivityView(HUDA.AsActor(), POSTED, GoalActivityKind.Made)], false, GOAL_CALENDAR);

    public static readonly GoalProgress NO_PROGRESS = new()
    {
        Measure = GoalMeasure.NONE,
        Line = 0,
        LineStartedAt = POSTED,
        Current = null,
        CurrentAt = POSTED,
        Values = [],
        EarlierValues = [],
        CanSetValue = true,
    };

    public static readonly PortfolioProjectFacts LAUNCH_FACTS = new(SAAD, new MilestoneProgress(3, 1, new MilestoneView(41, "Beta", new DateOnly(2027, 2, 1), false, false)), 2,
        new DateTimeOffset(2026, 7, 1, 9, 0, 0, TimeSpan.Zero), new DateOnly(2026, 6, 1), 4);
    public static readonly PortfolioProjectFacts IDEAS_FACTS = new(null, null, 0, null, null, 0);

    public static readonly PortfolioProjectRow LAUNCH_ROW = new(100 + LAUNCH, LAUNCH, "Launch", ItemVisibility.Public, "الشخصيات", LAUNCH_HEADLINE, LAUNCH_FACTS, []);
    public static readonly PortfolioProjectRow IDEAS_ROW = new(100 + IDEAS, IDEAS, "أفكار", ItemVisibility.Public, "Art", IDEAS_HEADLINE, IDEAS_FACTS, []);

    public static readonly PortfolioDetail ROADMAP_DETAIL = new(ROADMAP, "خارطة الطريق", ItemVisibility.Public, ART, "Art", true, true, [], [], [LAUNCH_ROW, IDEAS_ROW], 0,
        [PortfolioColumn.OwningTeam, PortfolioColumn.ProjectOwner, PortfolioColumn.MilestoneProgress, PortfolioColumn.LateTasks, PortfolioColumn.LastStatusUpdate], []);

    public static readonly StatusUpdateList NO_STATUS_UPDATES = new(true, null, []);

    public static readonly ProjectSettings LAUNCH_SETTINGS = new(LAUNCH, "Launch", CHARACTERS, "الشخصيات", ItemVisibility.Public, true, false);

    public static readonly ProjectDetail LAUNCH_WITH_CLOSED_TASKS = LAUNCH_DETAIL with
    {
        Sections =
        [
            new SectionView(null, null, [new TaskRow(SETUP_TASK, "Set up the rig", WorkStatus.InProgress, 2), new TaskRow(SHIPPED_TASK, "Ship the rig", WorkStatus.Done, 0)]),
            new SectionView(SECTION, "Polish", [new TaskRow(REVIEW_TASK, "Review shots", WorkStatus.ToDo, 0), new TaskRow(DROPPED_TASK, "Drop the cape", WorkStatus.Rejected, 0)]),
        ],
    };

    /// <summary>The Weekly capacity defaults the workspace holds: 6 tasks a week and a Number field with none.</summary>
    public static readonly IReadOnlyList<WeeklyCapacityLine> CAPACITY_DEFAULTS =
    [
        new WeeklyCapacityLine(WeeklyCapacityMeasure.TASK_COUNT, 6m, null),
        new WeeklyCapacityLine(WeeklyCapacityMeasure.OfNumber("Story points"), null, null),
    ];

    public static readonly TeamList TEAM_LIST = new(true,
    [
        new TeamSummary(ART, "Art", null, ADMIN_RIGHTS),
        new TeamSummary(CHARACTERS, "الشخصيات", ART, ADMIN_RIGHTS),
        new TeamSummary(ENGINEERING, "Engineering", null, ADMIN_RIGHTS),
        new TeamSummary(RIGGING, "Rigging", CHARACTERS, ADMIN_RIGHTS),
    ], TeamSource.Hasana);

    /// <summary>A Report without figures.</summary>
    public static readonly WorkReport EMPTY_REPORT = new(new ReportDates(default, default), new CycleFigures(), new CycleFigures(), new ReviewFigures(), new ReviewFigures())
    {
        LeftOut = 0,
        Points = [],
        Breakdown = null,
        Awaited = null,
        Given = null,
    };

    private static readonly IReadOnlyList<TeamMember> CHARACTERS_MEMBERS =
    [
        new TeamMember(SAAD.Id, SAAD.Name, TeamRole.Lead),
        new TeamMember(MONA.Id, MONA.Name, TeamRole.Member),
    ];

    /// <summary>A task with nothing on it but its name, which a test gives what it is about with a <c>with</c> expression.</summary>
    public static readonly TaskDetail BARE_TASK_DETAIL = new(
        Id: 1,
        ProjectId: 1,
        ProjectName: "Release",
        ParentId: null,
        Name: "Ship feature",
        Description: string.Empty,
        DescriptionHtml: string.Empty,
        Status: WorkStatus.InProgress,
        CanEdit: true,
        SubtaskSections: [new SectionView(null, null, [])],
        Assignee: null,
        CanAssign: false,
        Homes: [],
        Fields: [],
        Tags: [],
        Followers: [],
        IsFollowing: false,
        CanAddToProject: false,
        Dependencies: TaskDependencies.None);

    public static readonly TaskDetail SETUP_TASK_DETAIL = new(
        SETUP_TASK, LAUNCH, "Launch", null, "Set up the rig",
        "Rig the **hero**", "<p>Rig the <strong>hero</strong></p>", WorkStatus.InProgress, true,
        [new SectionView(null, null, [new TaskRow(SKELETON_TASK, "Skeleton", WorkStatus.Done, 0), new TaskRow(42, "Skin weights", WorkStatus.ToDo, 0)])], null, true,
        [new TaskHomeView(IDEAS, "أفكار", null, null, true)],
        [
            new TaskFieldView(1, "Notes", CustomFieldKind.Text, [], "Mind the hands", null, null, ProjectId: IDEAS),
            new TaskFieldView(2, "Story points", CustomFieldKind.Number, [], null, 3.5m, null, ProjectId: IDEAS),
            new TaskFieldView(3, "Size", CustomFieldKind.Dropdown, [new CustomFieldOptionSummary(10, "Small"), new CustomFieldOptionSummary(11, "Large")], null, null, 11, ProjectId: IDEAS),
        ],
        [new TagSummary(1, "Urgent", TagColour.Blue)], [HUDA_KARIM], false, true, TaskDependencies.None, CanFollow: true);

    private static readonly TaskDetail REVIEW_TASK_DETAIL = new(
        REVIEW_TASK, LAUNCH, "Launch", null, "Review shots",
        string.Empty, string.Empty, WorkStatus.ToDo, true, [new SectionView(null, null, [])], null, true, [], [], [], [], false, true, TaskDependencies.None);

    public static readonly TaskDetail SKELETON_TASK_DETAIL = new(
        SKELETON_TASK, LAUNCH, "Launch", SETUP_TASK, "Skeleton", string.Empty, string.Empty, WorkStatus.Done, true,
        [new SectionView(null, null, [])], null, true, [], [], [], [], false, true, TaskDependencies.None);

    public static readonly IReadOnlyList<CommentView> COMMENTS =
    [
        new CommentView(1, HUDA_AL_HARBI.AsActor(), "<p>Looks <strong>good</strong></p>", POSTED, false, false),
        new CommentView(2, MONA_AL_SAUD.AsActor(), "<p>Mine</p>", POSTED.AddHours(1), false, true),
    ];

    public static readonly IReadOnlyList<InboxItemView> INBOX_ITEMS =
    [
        new InboxItemView(1, NoticeKind.Assigned, MONA_AL_SAUD.AsActor(), 21, 1, "\u2068Mona Al-Saud\u2069 assigned you \u2068Set up the rig\u2069", POSTED.AddHours(2), true),
        new InboxItemView(2, NoticeKind.Assigned, MONA_AL_SAUD.AsActor(), 22, 1, "\u2068Mona Al-Saud\u2069 assigned you \u2068Review shots\u2069", POSTED.AddHours(1), false),
        new InboxItemView(3, NoticeKind.MentionedYou, MONA_AL_SAUD.AsActor(), 21, 1, "\u2068Mona Al-Saud\u2069 mentioned you in a comment on \u2068Set up the rig\u2069", POSTED, true),
    ];

    public static readonly IReadOnlyList<IntakeGroup> INTAKE_GROUPS =
    [
        new IntakeGroup(ART, "Art",
        [
            new IntakeRow(21, "Set up the rig", WorkStatus.ToDo, MONA_AL_SAUD, HUDA_KARIM),
        ], []),
        new IntakeGroup(CHARACTERS, "Characters", [], []),
    ];

    public static readonly TaskTagChoices TAG_CHOICES = new(
        [new TagSummary(2, "Hero art", TagColour.Red), new TagSummary(1, "Urgent", TagColour.Blue)], new TagProject(9, "Ideas"));

    public static readonly IReadOnlyList<ActivityView> ACTIVITY =
    [
        new ActivityView(MONA_AL_SAUD.AsActor(), POSTED.AddHours(6), ActivityKind.SubtaskMoved, null, "Outline", null),
        new ActivityView(HUDA_AL_HARBI.AsActor(), POSTED.AddHours(5), ActivityKind.Assigned, null, null, MONA_AL_SAUD),
        new ActivityView(HUDA_AL_HARBI.AsActor(), POSTED.AddHours(4), ActivityKind.SubtaskAdded, null, "Outline", null),
        new ActivityView(MONA_AL_SAUD.AsActor(), POSTED.AddHours(3), ActivityKind.StatusChanged, "ToDo", "InProgress", null),
        new ActivityView(MONA_AL_SAUD.AsActor(), POSTED.AddHours(2), ActivityKind.DescriptionChanged, null, null, null),
        new ActivityView(MONA_AL_SAUD.AsActor(), POSTED.AddHours(1), ActivityKind.Renamed, "Sketch", "Sketch the hero", null),
        new ActivityView(MONA_AL_SAUD.AsActor(), POSTED, ActivityKind.Created, null, null, null),
    ];

    /// <summary>The route handlers registered by <see cref="Configure" />, built once and shared across tests.</summary>
    private static readonly IReadOnlyDictionary<string, Func<JsonElement[], Task<object?>>> DEFAULTS = BuildDefaults();

    /// <summary>Configures <paramref name="server" /> with default answers for the shared remote services.</summary>
    public static void Configure(FakeRemoteServer server) => server.UseDefaults(DEFAULTS);

    /// <summary>A list of <paramref name="goals" />, each at the top, nowhere yet and without sub-goals.</summary>
    public static GoalList GoalsAtTop(params GoalSummary[] goals) =>
        new([.. goals.Select(goal => new GoalListRow(goal, null, 0, 0))], [], [.. goals.Select(goal => goal.Period).Distinct()], [.. goals.Select(goal => goal.Owner).OfType<PersonSummary>().Distinct()]);

    public static void AnswerProject(FakeRemoteServer server, ProjectDetail launch) =>
        server.Answer<IProjectService, ProjectQuery, ProjectDetail>(service => service.GetProjectAsync(default!, default), query =>
        {
            if (query.ProjectId != launch.Id)
                throw new RefusedException(Refusal.UnknownProject);

            ProjectDetail shown = query.Filter is { } filter ? launch with { Filter = filter } : launch;
            return shown with { WindowDays = query.WindowDays ?? shown.WindowDays, Since = query.Since };
        });

    /// <summary>What a device stores of a task that shows nothing but itself.</summary>
    public static CopiedTask CopyOf(long taskId) => new() { Task = BARE_TASK_DETAIL with { Id = taskId }, Comments = [], Activity = TaskActivityAnswers.LatestOf([]), RecordedDecisions = [] };

    public static void AnswerInbox(FakeRemoteServer server, IReadOnlyList<InboxItemView> items)
    {
        server.Answer<IInboxService, IReadOnlyList<InboxQueueSummary>>(service => service.GetQueuesAsync(default),
            Enum.GetValues<InboxQueue>().Select(queue => new InboxQueueSummary(queue, items.Count(item => InboxItem.QueueOf(item.Kind, default) == queue && item.IsNew))).ToArray());
        server.Answer<IInboxService, InboxQueue, IReadOnlyList<InboxItemView>>(service => service.GetItemsAsync(default, default),
            queue => items.Where(item => InboxItem.QueueOf(item.Kind, default) == queue).ToArray());
    }

    public static TeamList TeamListWithRights(Func<TeamSummary, TeamRights> rights) =>
        new(false, TEAM_LIST.Teams.Select(team => team with { Rights = rights(team) }).ToList(), TEAM_LIST.Source);

    /// <summary>Has the reader hold <paramref name="rights" /> in each team, and work on the <see cref="PROJECTS" /> of those that let them.</summary>
    public static void AnswerRights(FakeRemoteServer server, Func<TeamSummary, TeamRights> rights)
    {
        TeamList teams = TeamListWithRights(rights);
        HashSet<long> workedIds = teams.ListWorked().Select(team => team.Id).ToHashSet();
        server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), teams);
        server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetWorkedProjectsAsync(default), PROJECTS.Where(project => workedIds.Contains(project.TeamId)).ToList());
    }

    /// <summary><paramref name="list" /> with the team <paramref name="teamId" /> retired.</summary>
    public static TeamList Retiring(TeamList list, long teamId) => list with { Teams = list.Teams.Select(team => team with { IsRetired = team.Id == teamId }).ToList() };

    private static IReadOnlyDictionary<string, Func<JsonElement[], Task<object?>>> BuildDefaults()
    {
        FakeRemoteServer server = new();
        ConfigureIdentityAndAdmin(server);
        ConfigureTeamsAndProjects(server);
        ConfigureTasksAndCollaboration(server);
        return server.SnapshotHandlers();
    }

    private static void ConfigureIdentityAndAdmin(FakeRemoteServer server)
    {
        server.Answer<ISearchService, SearchNames>(service => service.NameAsync(default!, default), new SearchNames([]));
        server.Answer<ISearchService, IReadOnlyList<SearchSuggestion>>(service => service.SuggestAsync(default!, default), []);
        server.Answer<IMentionService, IReadOnlyList<MentionSuggestion>>(service => service.SuggestAsync(default!, default), []);
        server.Answer<IMentionService, FoundMention>(service => service.FindAsync(default!, default), new FoundMention(null));
        server.Answer<ITaskTemplateService, ExpectedDeliverableOptions>(service => service.GetExpectedOptionsAsync(0, default), ExpectedDeliverableOptions.NONE);
        server.Answer<IAboutService, AboutInfo>(service => service.GetAboutAsync(default), new AboutInfo("1.2.3", "Initial"));

        server.Answer<ISetupService, SetupOutcome>(service => service.SetUpAsync(default!, default), new SetupOutcome(false));

        server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, ADMIN, false));
        server.Answer<ISignInService>(service => service.SignInAsync(default!, default));
        server.Answer<ISignInService>(service => service.SignOutAsync(default));
        server.Answer<ISignInService, string>(service => service.StartProviderSignInAsync(default!, default), PROVIDER_ADDRESS);
        server.Answer<ISignInService, FinishedProviderSignIn>(service => service.FinishProviderSignInAsync(default!, default), new FinishedProviderSignIn(null));
        server.Answer<ISignInService>(service => service.SignInWithAdminSignInLinkAsync(default!, default));

        server.Answer<IPushDeviceService, PushSetup>(service => service.GetAsync(default), new PushSetup("the-public-key", false, []));
        server.Answer<IPushDeviceService>(service => service.TurnOnAsync(default!, default));
        server.Answer<IPushDeviceService, bool>(service => service.RenewAsync(default!, default), true);
        server.Answer<IPushDeviceService>(service => service.RemoveAsync(default, default));
        server.Answer<INoticeChoiceService, IReadOnlyList<NoticeChoiceView>>(service => service.GetAsync(default), NoticeChoiceView.ListOf([], hasSlack: false));
        server.Answer<INoticeChoiceService>(service => service.SetAsync(default!, default));
        server.Answer<IDailyCheckService, DailyCheckSettings>(service => service.GetAsync(default), new DailyCheckSettings(false, true, [], false));
        server.Answer<ISlackTieService, IReadOnlyList<SlackTieView>>(service => service.GetAsync(default), []);
        server.Answer<ISlackTieService, UnrecognisedSlackAccounts>(service => service.FindUnrecognisedAsync(default), new UnrecognisedSlackAccounts([], []));
        server.Answer<ISlackLinkService, SlackLinkView>(service => service.GetAsync(default), SlackLinkView.NOT_CONNECTED);

        server.Answer<ISignInProviderService, SignInProviderSettings>(service => service.GetSettingsAsync(default), new SignInProviderSettings(null, true, false));
        server.Answer<ISignInProviderService, SignInProviderSettings>(service => service.ConnectAsync(default!, default), new SignInProviderSettings(null, true, false));
        server.Answer<ISignInProviderService, SignInProviderSettings>(service => service.SwitchPasswordSignInAsync(default!, default), new SignInProviderSettings(null, true, false));
        server.Answer<ISignInProviderService, SignInProviderSettings>(service => service.DisconnectAsync(default), new SignInProviderSettings(null, true, false));

        server.Answer<IPasswordResetService>(service => service.RequestAsync(default!, default));
        server.Answer<IPasswordResetService, PasswordResetDetails>(service => service.OpenAsync(default!, default), new PasswordResetDetails(false));
        server.Answer<IPasswordResetService, SavedPassword>(service => service.ResetAsync(default!, default), SavedPassword.ForSessionHere);

        server.Answer<IAuthenticatorCodeService, AuthenticatorCodeStatus>(service => service.GetStatusAsync(default), new AuthenticatorCodeStatus(true, false, false, true));
        server.Answer<IAuthenticatorCodeService, AuthenticatorSetup>(service => service.StartSetupAsync(default), AUTHENTICATOR_SETUP);
        server.Answer<IAuthenticatorCodeService>(service => service.AddAsync(default!, default));
        server.Answer<IAuthenticatorCodeService>(service => service.RemoveAsync(default!, default));

        server.Answer<IPersonLanguageService>(service => service.SaveAsync(default, default));
        server.Answer<ILetterShortcutService>(service => service.SaveAsync(default, default));

        server.Answer<ISelectionService, SelectionStanding>(service => service.GetStandingAsync(default!, default), new SelectionStanding([], [], 0));
        server.Answer<ISelectionService, IReadOnlyList<TeamChoice>>(service => service.GetAssigneesAsync(default!, default), []);
        server.Answer<ISelectionService, SelectionStatusResult>(service => service.SetStatusAsync(default!, default), SelectionStatusResult.NONE);
        server.Answer<ISelectionService>(service => service.AddTagAsync(default!, default));
        server.Answer<ISelectionService>(service => service.RemoveTagAsync(default!, default));
        server.Answer<ISelectionService>(service => service.FollowAsync(default!, default));
        server.Answer<ISelectionService>(service => service.StopFollowingAsync(default!, default));
        server.Answer<ISelectionService>(service => service.DeleteAsync(default!, default));
        server.Answer<ISelectionService>(service => service.AssignAsync(default!, default));
        server.Answer<ISelectionService>(service => service.SetRequestedDateAsync(default!, default));
        server.Answer<ISelectionService>(service => service.SetFieldValueAsync(default!, default));
        server.Answer<ISelectionService>(service => service.MoveAsync(default!, default));
        server.Answer<ISelectionService>(service => service.MoveMyTasksAsync(default!, default));
        server.Answer<ISelectionService>(service => service.AddToProjectAsync(default!, default));
        server.Answer<ISelectionService>(service => service.RemoveFromProjectAsync(default!, default));
        server.Answer<ISelectionService>(service => service.ForwardAsync(default!, default));
        server.Answer<ISelectionService>(service => service.ClaimAsync(default!, default));
        server.Answer<ISelectionService, SelectionStatusResult>(service => service.DeclineAsync(default!, default), SelectionStatusResult.NONE);
        server.Answer<ISelectionService>(service => service.ReturnToIntakeAsync(default!, default));
        server.Answer<ISelectionService>(service => service.HandOffAsync(default!, default));
        server.Answer<ISelectionService, SelectionDatesResult>(service => service.ChangeDatesAsync(default!, default), new SelectionDatesResult(0));

        server.Answer<IDeletionService>(service => service.DeleteTaskAsync(0, default));
        server.Answer<ITaskCopyService, long>(service => service.DuplicateAsync(default!, default), 98);
        server.Answer<IDraftService, FoundDraft>(service => service.GetDraftAsync(default, default), new FoundDraft(null));
        server.Answer<IDraftService, long>(service => service.SaveDraftAsync(default!, default), 1);
        server.Answer<IDraftService>(service => service.DiscardDraftAsync(default, default));
        server.Answer<IDraftService, IReadOnlyList<DraftSummary>>(service => service.GetMyDraftsAsync(default), []);
        server.Answer<IFormDraftService, FoundFormDraft>(service => service.GetFormDraftAsync(Guid.Empty, default), new FoundFormDraft(null));
        server.Answer<IFormDraftService, long>(service => service.SaveFormDraftAsync(default!, default), 1);
        server.Answer<IFormDraftService>(service => service.DiscardFormDraftAsync(0, default));
        server.Answer<IDeletionService>(service => service.DeleteProjectAsync(0, default));
        server.Answer<IDeletionService>(service => service.RestoreAsync(default!, default));
        server.Answer<IDeletionService>(service => service.PurgeAsync(default!, default));

        server.Answer<IPersonService, IReadOnlyList<ListedPerson>>(service => service.ListAsync(default), Array.Empty<ListedPerson>());
        server.Answer<IPersonService>(service => service.DeactivateAsync(0, default));
        server.Answer<IPersonService>(service => service.ReactivateAsync(0, default));
        server.Answer<IPersonService>(service => service.MakeWorkspaceAdminAsync(0, default));
        server.Answer<IPersonService>(service => service.RemoveWorkspaceAdminAsync(0, default));
        server.Answer<IPersonService>(service => service.RemoveAuthenticatorCodeAsync(0, default));
        server.Answer<IPasswordChangeService>(service => service.ChangeAsync(default!, default));

        server.Answer<IInviteService, IReadOnlyList<WaitingInvite>>(service => service.ListAsync(default), Array.Empty<WaitingInvite>());
        server.Answer<IInviteService, SentInvite>(service => service.InviteAsync(default!, default), new SentInvite(1, "Omar Haddad", TOKEN, false));
        server.Answer<IInviteService, long, SentInvite>(service => service.ResendAsync(0, default), inviteId => new SentInvite(inviteId, "Sara", TOKEN, false));
        server.Answer<IInviteService>(service => service.CancelAsync(0, default));
        server.Answer<IInviteService, InviteDetails>(service => service.OpenAsync(default!, default), INVITE_DETAILS);
        server.Answer<IInviteService, SavedPassword>(service => service.AcceptAsync(default!, default), SavedPassword.ForSessionHere);

        server.Answer<IOrganisationSettingsService, OrganisationSettings>(service => service.GetAsync(default), new OrganisationSettings { TimeZone = "Asia/Riyadh", WorkWeek = SetupForm.DEFAULT_WORK_WEEK, UploadCeilingMegabytes = 100 });
        server.Answer<IOrganisationSettingsService>(service => service.ChangeAsync(default!, default));
        server.Answer<ITurnstileService, TurnstileSettings>(service => service.GetSettingsAsync(default), new TurnstileSettings(null, TurnstileKeyState.Unchecked));
        server.Answer<IOrganisationSettingsService, MissingAuthenticatorCodes>(service => service.GetMissingAuthenticatorCodesAsync(default), new MissingAuthenticatorCodes(0, false));
        server.Answer<IOrganisationSettingsService, int>(service => service.CountFormsOpenToAnyoneAsync(default), 0);
        server.Answer<IOrganisationBrandingService, OrganisationBranding>(service => service.GetAsync(default), new OrganisationBranding());
        server.Answer<IOrganisationBrandingService>(service => service.ChangeAsync(default!, default));
        server.Answer<IOrganisationSettingsService, IReadOnlyList<SettingChange>>(service => service.GetChangesAsync(default), Array.Empty<SettingChange>());

        server.Answer<IWeeklyCapacityService, IReadOnlyList<WeeklyCapacityLine>>(service => service.GetDefaultsAsync(default), CAPACITY_DEFAULTS);
        server.Answer<IWeeklyCapacityService, IReadOnlyList<MemberWeeklyCapacities>>(service => service.GetForWorkspaceAsync(default),
            new[] { HUDA, SAAD, MONA }.Select(person => new MemberWeeklyCapacities(person.Id, CAPACITY_DEFAULTS)).ToList());
        server.Answer<IWeeklyCapacityService, long, IReadOnlyList<MemberWeeklyCapacities>>(service => service.GetForTeamAsync(0, default),
            teamId => (teamId == CHARACTERS ? CHARACTERS_MEMBERS : Array.Empty<TeamMember>()).Select(member => new MemberWeeklyCapacities(member.PersonId, CAPACITY_DEFAULTS)).ToList());
        server.Answer<IWeeklyCapacityService>(service => service.SetDefaultAsync(default!, default));
        server.Answer<IWeeklyCapacityService>(service => service.SetOverrideAsync(default!, default));

        server.Answer<IPersonPictureService, IReadOnlyList<ShownPersonPicture>>(service => service.GetPicturesAsync(default), []);
        server.Answer<IPersonPictureService, IReadOnlyList<PickablePersonPicture>>(service => service.GetPickableAsync(default), []);
        server.Answer<IWorkingCalendarService, CalendarSettings>(service => service.GetCalendarSettingsAsync(default), new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh"));

        server.Answer<IAgentConnectionService, OwnAgentConnections>(service => service.GetOwnAsync(default), new OwnAgentConnections(MCP_ADDRESS, [CONNECTION]));
        server.Answer<IAgentConnectionService, AllAgentConnections>(service => service.GetAllAsync(default), new AllAgentConnections([CONNECTION], [], []));
        server.Answer<IAgentConnectionService>(service => service.RevokeAsync(0, default));
        server.Answer<IAgentConnectionService>(service => service.BlockClientAsync(0, default));
        server.Answer<IAgentConnectionService>(service => service.UnblockClientAsync(0, default));

        server.Answer<IAgentConsentService, ConsentView>(service => service.DescribeAsync(default!, default), CONSENT);
        server.Answer<IAgentConsentService, string>(service => service.ApproveAsync(default!, default), CONSENT.ReturnAddress + "?code=the-code");
        server.Answer<IAgentConsentService, string>(service => service.DenyAsync(default!, default), CONSENT.ReturnAddress + "?error=access_denied");
    }

    private static void ConfigureTeamsAndProjects(FakeRemoteServer server)
    {
        server.Answer<ITeamSourceService, TeamSourceSettings>(service => service.GetAsync(default), new TeamSourceSettings(TeamSource.Hasana, true, [], [], [], true, true));
        server.Answer<ITeamSourceService, TeamSourceSettings>(service => service.SwitchAsync(default!, default), new TeamSourceSettings(TeamSource.Hasana, true, [], [], [], true, true));
        server.Answer<ITeamSourceService, TeamSourceSettings>(service => service.MapGroupAsync(default!, default), new TeamSourceSettings(TeamSource.Hasana, true, [], [], [], true, true));
        server.Answer<ITeamSourceService, TeamSourceSettings>(service => service.UnmapGroupAsync(0, default), new TeamSourceSettings(TeamSource.Hasana, true, [], [], [], true, true));

        server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), TEAM_LIST);
        server.Answer<IAsanaMappingService, AsanaMappingView>(service => service.GetAsync(default!, default), new AsanaMappingView([], 0, [], [], 0));
        server.Answer<IImportLoadService, ImportReportView>(service => service.GetReportAsync(default!, default), ImportReportView.NONE);
        server.Answer<ITeamService, long, IReadOnlyList<TeamMember>>(service => service.GetMembersAsync(0, default),
            teamId => teamId == CHARACTERS ? CHARACTERS_MEMBERS : Array.Empty<TeamMember>());
        server.Answer<ITeamService, IReadOnlyList<PersonSummary>>(service => service.GetPeopleAsync(default), [HUDA, SAAD, MONA]);
        server.Answer<ITeamService, long>(service => service.CreateTeamAsync(default!, default), 101L);
        server.Answer<ITeamService>(service => service.RenameTeamAsync(default!, default));
        server.Answer<ITeamService>(service => service.MoveTeamAsync(default!, default));
        server.Answer<ITeamService>(service => service.SetMemberAsync(default!, default));
        server.Answer<ITeamService>(service => service.RemoveMemberAsync(0, 0, default));
        server.Answer<ITeamService, int>(service => service.CountTasksLeftByAsync(0, 0, default), 0);
        server.Answer<ITeamService, long, TeamPolicies>(service => service.GetPoliciesAsync(0, default),
            teamId => new TeamPolicies(teamId, false, false, Team.DEFAULT_TRIAGE_TARGET_WORKING_DAYS, [], [], [], []));
        server.Answer<ITeamService>(service => service.ChangePoliciesAsync(default!, default));

        server.Answer<IFormService, bool>(service => service.HasOfferedFormsAsync(default), false);
        server.Answer<IFormService, IReadOnlyList<OfferedForm>>(service => service.GetOfferedFormsAsync(default!, default), Array.Empty<OfferedForm>());
        server.Answer<ITaskFormService, IReadOnlyList<OfferedForm>>(service => service.GetAssignmentFormsAsync(default!, default), Array.Empty<OfferedForm>());

        server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetProjectsAsync(default), PROJECTS);
        server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetActiveProjectsAsync(default), PROJECTS);
        server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetWorkedProjectsAsync(default), []);
        AnswerProject(server, LAUNCH_DETAIL);
        server.Answer<IProjectService, ProjectSettings>(service => service.GetProjectSettingsAsync(0, default), LAUNCH_SETTINGS);
        server.Answer<IGoalService, GoalList>(service => service.GetGoalsAsync(default!, default), GoalsAtTop([.. GOALS]));
        server.Answer<IGoalService, GoalChoices>(service => service.GetChoicesAsync(default), new GoalChoices(false, GOAL_CALENDAR));
        server.Answer<IGoalService, long>(service => service.CreateGoalAsync(default!, default), GROWTH);
        server.Answer<IGoalService, GoalDetail>(service => service.GetGoalAsync(0, default), GROWTH_DETAIL);
        server.Answer<IGoalService, IReadOnlyList<PersonSummary>>(service => service.GetOwnerCandidatesAsync(0, default), new[] { HUDA, SAAD });
        server.Answer<IGoalService>(service => service.RenameAsync(default!, default));
        server.Answer<IGoalService>(service => service.DescribeAsync(default!, default));
        server.Answer<IGoalService>(service => service.SetOwnerAsync(default!, default));
        server.Answer<IGoalService>(service => service.SetPeriodAsync(default!, default));
        server.Answer<IGoalService>(service => service.SetCadenceAsync(default!, default));
        server.Answer<IGoalService>(service => service.SetVisibilityAsync(default!, default));
        server.Answer<IGoalService>(service => service.AddMemberAsync(default!, default));
        server.Answer<IGoalService>(service => service.RemoveMemberAsync(default!, default));
        server.Answer<IGoalService>(service => service.DeleteAsync(0, default));
        server.Answer<IGoalProgressService, GoalProgress>(service => service.GetProgressAsync(0, default), NO_PROGRESS);
        server.Answer<IGoalProgressService>(service => service.SetMeasureAsync(default!, default));
        server.Answer<IGoalProgressService>(service => service.SetValueAsync(default!, default));
        server.Answer<IGoalProgressService>(service => service.RemoveValueAsync(0, 0, default));
        server.Answer<IGoalStatusUpdateService, GoalStatusUpdateList>(service => service.GetStatusUpdatesAsync(0, default), new GoalStatusUpdateList(false, null, []));
        server.Answer<IGoalStatusUpdateService, long>(service => service.PostAsync(default!, default), 1);
        server.Answer<IGoalStatusUpdateService>(service => service.EditAsync(default!, default));
        server.Answer<IGoalStatusUpdateService>(service => service.DeleteAsync(0, default));
        server.Answer<IGoalStatusUpdateService>(service => service.CloseAsync(default!, default));
        server.Answer<IGoalStatusUpdateService>(service => service.ReopenAsync(0, default));
        server.Answer<IGoalConnectionService, GoalConnections>(service => service.GetConnectionsAsync(0, default), new GoalConnections([], [], [], false, false));
        server.Answer<IGoalConnectionService, IReadOnlyList<GoalItemChoice>>(service => service.GetChoicesAsync(0, default, default), Array.Empty<GoalItemChoice>());
        server.Answer<IGoalConnectionService>(service => service.ConnectAsync(default!, default));
        server.Answer<IGoalConnectionService>(service => service.DisconnectAsync(default!, default));
        server.Answer<IGoalConnectionService>(service => service.SetWeightAsync(default!, default));
        server.Answer<IPortfolioService, IReadOnlyList<PortfolioSummary>>(service => service.GetPortfoliosAsync(default), PORTFOLIOS);
        server.Answer<IProjectTemplateService, IReadOnlyList<ProjectTemplateSummary>>(service => service.GetTemplatesAsync(default), Array.Empty<ProjectTemplateSummary>());
        server.Answer<IProjectTemplateService, IReadOnlyList<ProjectTemplateSummary>>(service => service.GetTeamTemplatesAsync(0, default), Array.Empty<ProjectTemplateSummary>());
        server.Answer<IPortfolioService, PortfolioDetail>(service => service.GetPortfolioAsync(0, default), ROADMAP_DETAIL);
        server.Answer<IPortfolioService, long, PortfolioSummary>(service => service.GetPortfolioSummaryAsync(0, default), id => PORTFOLIOS.First(portfolio => portfolio.Id == id));
        server.Answer<IPortfolioService, long>(service => service.CreatePortfolioAsync(default!, default), ROADMAP);
        server.Answer<IPortfolioService>(service => service.ChangeItemsAsync(default!, default));
        server.Answer<IPortfolioService>(service => service.MoveItemAsync(default!, default));
        server.Answer<IPortfolioService, IReadOnlyList<PortfolioMilestone>>(service => service.GetMilestonesAsync(0, default), Array.Empty<PortfolioMilestone>());
        server.Answer<IPortfolioService>(service => service.RenameAsync(default!, default));
        server.Answer<IPortfolioService>(service => service.SetColumnShownAsync(default!, default));
        server.Answer<IPortfolioFieldService, long>(service => service.CreateFieldAsync(default!, default), 1);
        server.Answer<IPortfolioFieldService>(service => service.EditFieldAsync(default!, default));
        server.Answer<IPortfolioFieldService>(service => service.MoveFieldAsync(default!, default));
        server.Answer<IPortfolioFieldService>(service => service.DeleteFieldAsync(0, default));
        server.Answer<IPortfolioFieldService>(service => service.SetValueAsync(default!, default));
        server.Answer<IPortfolioService>(service => service.SetVisibilityAsync(default!, default));
        server.Answer<IPortfolioService>(service => service.AddMemberAsync(default!, default));
        server.Answer<IPortfolioService>(service => service.RemoveMemberAsync(default!, default));
        server.Answer<IPortfolioService>(service => service.DeletePortfolioAsync(0, default));
        server.Answer<IAccessRequestService, IReadOnlyList<HiddenItemRow>>(service => service.GetHiddenItemsAsync(0, default), Array.Empty<HiddenItemRow>());
        server.Answer<IAccessRequestService, IReadOnlyList<HiddenItemRow>>(service => service.GetHiddenGoalItemsAsync(0, default), Array.Empty<HiddenItemRow>());
        server.Answer<IAccessRequestService>(service => service.RequestAsync(default!, default));
        server.Answer<IAccessRequestService>(service => service.GrantAsync(0, default));
        server.Answer<IAccessRequestService>(service => service.DeclineAsync(default!, default));
        server.Answer<IProjectDecisionsService, ProjectDecisions>(service => service.GetAsync(default!, default), new ProjectDecisions([], [], false, false, new FoldedPage<ProjectDecisionEntry>([], 0, false), new FoldedPage<RecordedDecisionSummary>([], 0, false)));
        server.Answer<IRecordedDecisionService, IReadOnlyList<RecordedDecisionSummary>>(service => service.GetForTaskAsync(0, default), Array.Empty<RecordedDecisionSummary>());
        server.Answer<IActivityGridService, ActivityGridView>(service => service.GetAsync(default!, default), new ActivityGridView(new DateOnly(2025, 12, 9), new DateOnly(2026, 12, 8), [], []));
        server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default), LAUNCH_OVERVIEW);
        server.Answer<IProjectOverviewService, ActivityPage<ProjectActivityView>>(service => service.GetActivityAsync(default!, default), new ActivityPage<ProjectActivityView>([], false));
        server.Answer<IProjectOverviewService>(service => service.DescribeProjectAsync(default!, default));
        server.Answer<IStatusUpdateService, StatusUpdateList>(service => service.GetStatusUpdatesAsync(0, default), NO_STATUS_UPDATES);
        server.Answer<IStatusUpdateCommentService, IReadOnlyDictionary<long, IReadOnlyList<CommentView>>>(service => service.GetCommentsAsync(default!, default), new Dictionary<long, IReadOnlyList<CommentView>>());
        server.Answer<IStatusUpdateCommentService, long>(service => service.AddCommentAsync(default!, default), 201L);
        server.Answer<IStatusUpdateCommentService>(service => service.DeleteCommentAsync(0, default));
        server.Answer<IStatusUpdateCommentService>(service => service.RestoreCommentAsync(0, default));
        server.Answer<IStatusUpdateService, StatusCadenceView>(service => service.GetCadenceAsync(0, default), new StatusCadenceView(StatusCadence.EveryTwoWeeks, IsDelivery: true, CanEdit: true));
        server.Answer<IStatusUpdateService>(service => service.SetCadenceAsync(default!, default));
        server.Answer<IProjectService, IReadOnlyList<PersonSummary>>(service => service.GetOwnerCandidatesAsync(0, default), Array.Empty<PersonSummary>());
        server.Answer<IProjectService>(service => service.SetOwnerAsync(default!, default));
        server.Answer<IProjectRoleService, IReadOnlyList<PersonSummary>>(service => service.GetRoleCandidatesAsync(0, default), Array.Empty<PersonSummary>());
        server.Answer<IProjectRoleService>(service => service.SetRoleAsync(default!, default));
        server.Answer<IProjectRoleService>(service => service.RemoveRoleAsync(0, 0, default));
        server.Answer<IProjectService, ProjectReviewRules>(service => service.GetReviewRulesAsync(0, default), new ProjectReviewRules(true, false, [], true));
        server.Answer<IProjectService, IReadOnlyList<ProjectMemberSummary>>(service => service.GetMembersAsync(0, default), Array.Empty<ProjectMemberSummary>());
        server.Answer<IProjectService, long>(service => service.CreateProjectAsync(default!, default), 101L);
        server.Answer<IProjectService, long>(service => service.AddSectionAsync(default!, default), 201L);
        server.Answer<IProjectService>(service => service.SetReviewRulesAsync(default!, default));
        server.Answer<IProjectService, IReadOnlyList<PersonSummary>>(service => service.GetReviewerCandidatesAsync(0, default), [HUDA, SAAD, MONA]);
        server.Answer<IProjectService>(service => service.RenameAsync(default!, default));
        server.Answer<IProjectService>(service => service.SetTeamAsync(default!, default));
        server.Answer<IProjectService, IReadOnlyList<StandingLoss>>(service => service.GetTeamChangeLossesAsync(0, 0, default), Array.Empty<StandingLoss>());
        server.Answer<IProjectService>(service => service.RenameSectionAsync(default!, default));
        server.Answer<IProjectService>(service => service.MoveSectionAsync(default!, default));
        server.Answer<IProjectService>(service => service.RemoveSectionAsync(default!, default));
        server.Answer<IProjectService>(service => service.RestoreSectionAsync(default!, default));
        server.Answer<IProjectService>(service => service.FoldSectionAsync(default!, default));
        server.Answer<IProjectService>(service => service.AddMemberAsync(default!, default));
        server.Answer<IProjectService>(service => service.RemoveMemberAsync(default!, default));
        server.Answer<IProjectService>(service => service.SetVisibilityAsync(default!, default));
        server.Answer<IProjectService>(service => service.SetArchivedAsync(default!, default));
        server.Answer<IProjectService>(service => service.SetCompletedAsync(default!, default));
        server.Answer<IProjectService>(service => service.SetDatesAsync(default!, default));
        server.Answer<IProjectService>(service => service.SetShiftModeAsync(default!, default));
        server.Answer<IPinService, IReadOnlyList<PinListing>>(service => service.GetPinsAsync(default), []);
        server.Answer<IPinService>(service => service.PinAsync(default!, default));
        server.Answer<IPinService>(service => service.UnpinAsync(default, default));
        server.Answer<IPinService>(service => service.MovePinAsync(default!, default));
    }

    private static void ConfigureTasksAndCollaboration(FakeRemoteServer server)
    {
        server.Answer<IRuleService, RuleMatches>(service => service.CountMatchesAsync(default!, default), new RuleMatches(0));
        server.Answer<IRuleUseService, RulesAndFormsInUse>(service => service.FindRulesAndFormsUsingAsync(default!, default), new RulesAndFormsInUse([], 0, 0));
        server.Answer<IRuleService, RuleRunList>(service => service.GetRunsAsync(default!, default), new RuleRunList(0, [], RuleChoices.NONE, new SearchNames([])));
        server.Answer<ITaskFilterService, FilterChoices>(service => service.GetChoicesAsync(default, default), new FilterChoices([], [], [], [], [], [], [], null));
        server.Answer<ITaskFilterService, FilterGroup?, FilterGroup?>(service => service.MarkUnavailableAsync(default, default, default), filter => filter);
        server.Answer<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default), new PageDefault(null, true));
        server.Answer<ISavedViewService>(service => service.SaveDefaultAsync(default!, default));
        server.Answer<ISavedViewService, PageViews>(service => service.GetViewsAsync(default!, default), new PageViews([], true));
        server.Answer<ISavedViewService, FoundView>(service => service.GetViewAsync(default!, default), new FoundView(null));
        server.Answer<ISavedViewService, long>(service => service.CreateViewAsync(default!, default), 50L);
        server.Answer<ISavedViewService>(service => service.ChangeViewAsync(default!, default));
        server.Answer<ISavedViewService>(service => service.RenameViewAsync(default!, default));
        server.Answer<ISavedViewService>(service => service.DeleteViewAsync(default!, default));
        server.Answer<ISavedViewService>(service => service.SetDefaultViewAsync(default!, default));
        server.Answer<IPaletteService, IReadOnlyList<PaletteItem>>(service => service.FindAsync(default!, default), []);
        server.Answer<ISavedSearchService, IReadOnlyList<SavedSearchListing>>(service => service.GetSavedSearchesAsync(default), []);
        server.Answer<ISavedSearchService, FoundSavedSearch>(service => service.GetSavedSearchAsync(default, default), new FoundSavedSearch(null));
        server.Answer<ISavedSearchService, SavedSearchListing>(service => service.SaveSearchAsync(default!, default), new SavedSearchListing(60, "logo", MADE_SEARCH_KEY));
        server.Answer<ISavedSearchService>(service => service.ChangeSavedSearchAsync(default!, default));
        server.Answer<ISavedSearchService>(service => service.RenameSavedSearchAsync(default!, default));
        server.Answer<ISavedSearchService>(service => service.MoveSavedSearchAsync(default!, default));
        server.Answer<ISavedSearchService>(service => service.DeleteSavedSearchAsync(default, default));
        server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), MyTaskLists.Of());
        server.Answer<IMyWorkService, TodayView>(service => service.GetTodayAsync(default), new TodayView([], [], [], []));
        server.Answer<IMyWorkService, WaitingTasks>(service => service.GetWaitingTasksAsync(default!, default), new WaitingTasks(0, []));
        server.Answer<ITaskCalendarService, MyCalendar>(service => service.GetMineAsync(default!, default), new MyCalendar([], []));
        server.Answer<ITaskCalendarService, IReadOnlyList<CalendarTaskView>>(service => service.GetOfTeamAsync(default, default!, default), []);
        server.Answer<ITaskCalendarService, IReadOnlyList<ProjectChoice>>(service => service.GetProjectsTakingOwnAsync(default), []);
        server.Answer<IDeviceCopyService, CopiedItems, CopiedItems>(service => service.GetReadableAsync(default!, default), copied => copied);
        server.Answer<IDeviceCopyService, CopiedTasksQuery, IReadOnlyList<CopiedTask>>(service => service.GetTasksAsync(default!, default), query => query.TaskIds.Select(CopyOf).ToList());
        server.Answer<IDailyRoutineService, DailyRoutineView>(service => service.GetAsync(default), DailyRoutineView.NONE);
        server.Answer<IDailyRoutineService>(service => service.SkipTodayAsync(default));
        server.Answer<IDailyRoutineService>(service => service.NoteDoneSaidAsync(default));
        server.Answer<ITodaysUpdateService, TodaysUpdateView>(service => service.GetAsync(default), TodaysUpdateView.None(new DateOnly(2026, 12, 8)));
        server.Answer<ITodaysUpdateService>(service => service.SaveAsync(default!, default));
        server.Answer<IHomePageService, WidgetArrangement>(service => service.GetArrangementAsync(default), WidgetArrangement.START);
        server.Answer<IHomePageService>(service => service.AddWidgetAsync(default!, default));
        server.Answer<IHomePageService>(service => service.TickTeamsAsync(default!, default));
        server.Answer<IHomePageService>(service => service.UntickTeamAsync(default!, default));
        server.Answer<IHomePageService>(service => service.FollowOwnTeamsAsync(default!, default));
        server.Answer<IPrivateNoteService, IReadOnlyList<PrivateNoteSummary>>(service => service.GetNotesAsync(default), []);
        server.Answer<IWidgetNumbersService, MyNumbers>(service => service.GetMineAsync(default), new MyNumbers(0, 0, 0, 0, 0));
        server.Answer<IWidgetNumbersService, IReadOnlyList<TeamNumbers>>(service => service.GetTeamsAsync(default!, default), []);
        server.Answer<ITeamService, IReadOnlyList<TeamRoster>>(service => service.GetRostersAsync(default), []);
        server.Answer<IPersonPageService, IReadOnlyList<MemberWork>>(service => service.GetTeamWorkAsync(0, default), []);
        server.Answer<IWidgetProjectsService, WidgetProjects>(service => service.GetAsync(default!, default), new WidgetProjects(true, [], 0, 0));
        server.Answer<IWidgetDeadlinesService, WidgetDeadlines>(service => service.GetAsync(default!, default), new WidgetDeadlines(true, [], 0, 0, 0));
        server.Answer<IRecentActivityService, RecentActivity>(service => service.GetAsync(default!, default), new RecentActivity(true, [], false));
        server.Answer<IMyWorkService>(service => service.MoveAsync(default!, default));
        server.Answer<IMyWorkService>(service => service.SetFoldAsync(default!, default));
        server.Answer<IMyWorkService, long>(service => service.AddSectionAsync(default!, default), 1);
        server.Answer<IMyWorkService>(service => service.RenameSectionAsync(default!, default));
        server.Answer<IMyWorkService, IReadOnlyList<string>>(service => service.RemoveSectionAsync(default, default), []);
        server.Answer<IMyWorkService>(service => service.MoveSectionAsync(default!, default));
        server.Answer<IMyWorkService>(service => service.RestoreSectionAsync(default, default));
        server.Answer<ITaskService, long, TaskDetail>(service => service.GetTaskAsync(0, default), taskId => taskId switch
        {
            SETUP_TASK => SETUP_TASK_DETAIL,
            REVIEW_TASK => REVIEW_TASK_DETAIL,
            SKELETON_TASK => SKELETON_TASK_DETAIL,
            _ => throw new RefusedException(Refusal.UnknownTask),
        });
        server.Answer<ITaskService, IReadOnlyList<TaskRowRights>>(service => service.GetRowRightsAsync(default!, default), Array.Empty<TaskRowRights>());
        server.Answer<ITaskService, long>(service => service.QuickAddAsync(default!, default), 301L);
        server.Answer<ITaskService, NewTaskReach>(service => service.GetNewTaskReachAsync(0, default), NewTaskReach.NONE);
        server.Answer<ITaskService, NewTaskReach>(service => service.GetNewSubtaskReachAsync(0, default), NewTaskReach.NONE);
        server.Answer<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default),
            [HUDA_KARIM, MONA_AL_SAUD]);
        server.Answer<ITaskService, IReadOnlyList<TeamChoice>>(service => service.GetDestinationsAsync(0, default), Array.Empty<TeamChoice>());
        server.Answer<ITaskService, AssigneeLoads>(service => service.GetAssigneeLoadsAsync(0, default), AssigneeLoads.NONE);
        server.Answer<ITaskService, IReadOnlyList<RecentAssignee>>(service => service.GetRecentAssigneesAsync(0, false, default), Array.Empty<RecentAssignee>());
        server.Answer<ITaskService, long>(service => service.AddSubtaskAsync(default!, default), 401L);
        server.Answer<ITaskService, AssignmentChangeResult>(service => service.AssignTaskAsync(default!, default), new AssignmentChangeResult());
        server.Answer<ITaskUndoService>(service => service.UndoAsync(default, default));
        server.Answer<ITaskUndoService>(service => service.CloseAsync(default, default));
        server.Answer<ITaskUndoService, int>(service => service.UndoEachAsync(default!, default), 0);
        server.Answer<ITaskUndoService>(service => service.CloseEachAsync(default!, default));
        server.Answer<ITaskService>(service => service.ReturnTaskAsync(default!, default));
        server.Answer<ITaskService>(service => service.HandOffAsync(default!, default));
        server.Answer<ITaskService>(service => service.RenameTaskAsync(default!, default));
        server.Answer<ITaskService>(service => service.DescribeTaskAsync(default!, default));
        server.Answer<ITaskService, StatusChangeResult>(service => service.SetStatusAsync(default!, default), StatusChangeResult.NONE);
        server.Answer<ITaskService>(service => service.MoveSubtaskAsync(default!, default));

        server.Answer<ITaskHomeService>(service => service.AddHomeAsync(default!, default));
        server.Answer<ITaskHomeService>(service => service.RemoveHomeAsync(default!, default));
        server.Answer<ITaskHomeService>(service => service.MoveTaskAsync(default!, default));
        server.Answer<IDependencyService, DateChangeResult>(service => service.SetDependencyAsync(default!, default), new DateChangeResult());
        server.Answer<IDependencyService>(service => service.RemoveDependencyAsync(default!, default));

        server.Answer<ISubtaskSectionService, long>(service => service.AddSectionAsync(default!, default), 501L);
        server.Answer<ISubtaskSectionService>(service => service.RenameSectionAsync(default!, default));
        server.Answer<ISubtaskSectionService>(service => service.MoveSectionAsync(default!, default));
        server.Answer<ISubtaskSectionService>(service => service.RemoveSectionAsync(default!, default));

        server.Answer<ICustomFieldService, IReadOnlyList<CustomFieldSummary>>(service => service.GetProjectFieldsAsync(0, default), Array.Empty<CustomFieldSummary>());
        server.Answer<ICustomFieldService, IReadOnlyList<CloneableField>>(service => service.GetCloneableFieldsAsync(0, default), Array.Empty<CloneableField>());
        server.Answer<ICustomFieldService, long>(service => service.CreateCustomFieldAsync(default!, default), 1L);
        server.Answer<ICustomFieldService, long>(service => service.CloneCustomFieldAsync(default!, default), 2L);
        server.Answer<ICustomFieldService>(service => service.EditCustomFieldAsync(default!, default));
        server.Answer<ICustomFieldService>(service => service.MoveCustomFieldAsync(default!, default));
        server.Answer<ICustomFieldService>(service => service.SetFieldListingAsync(default!, default));
        server.Answer<ICustomFieldService>(service => service.SetFieldValueAsync(default!, default));

        server.Answer<ITagService, IReadOnlyList<ProjectTagView>>(service => service.GetProjectTagsAsync(0, default), Array.Empty<ProjectTagView>());
        server.Answer<ITagService, TaskTagChoices>(service => service.GetTaskTagChoicesAsync(default!, default), TAG_CHOICES);
        server.Answer<ITagService>(service => service.CreateTagAsync(default!, default));
        server.Answer<ITagService>(service => service.EditTagAsync(default!, default));
        server.Answer<ITagService>(service => service.RemoveProjectTagAsync(default!, default));
        server.Answer<ITagService>(service => service.AddTagAsync(default!, default));
        server.Answer<ITagService>(service => service.AddNewTagAsync(default!, default));
        server.Answer<ITagService>(service => service.RemoveTagAsync(default!, default));

        server.Answer<IFollowerService>(service => service.FollowTaskAsync(0, default));
        server.Answer<IFollowerService>(service => service.UnfollowTaskAsync(0, default));

        server.Answer<IRelatedTaskService>(service => service.RelateAsync(default!, default));
        server.Answer<IRelatedTaskService>(service => service.UnrelateAsync(default!, default));
        server.Answer<IRelatedTaskService, IReadOnlyList<SearchSuggestion>>(service => service.FindRelatableAsync(default!, default), []);

        server.Answer<ICommentService, IReadOnlyList<CommentView>>(service => service.GetCommentsAsync(0, default), COMMENTS);
        server.Answer<ICommentService, long>(service => service.AddCommentAsync(default!, default), 101L);
        server.Answer<ICommentService>(service => service.DeleteCommentAsync(0, default));
        server.Answer<ICommentService>(service => service.RestoreCommentAsync(0, default));

        server.Answer<ILikeService>(service => service.SetLikeAsync(default!, default));
        server.Answer<IAppreciationService>(service => service.GiveAppreciationAsync(default!, default));
        server.Answer<IAppreciationService>(service => service.ChangeAppreciationAsync(default!, default));
        server.Answer<IAppreciationService>(service => service.TakeBackAppreciationAsync(default, default));
        server.Answer<IAppreciationService, IReadOnlyList<AppreciationView>>(service => service.SeeAppreciationsAsync(default, default), Array.Empty<AppreciationView>());

        server.Answer<ITaskVisitService, TaskVisitView>(service => service.VisitAsync(default!, default), new TaskVisitView(null));
        server.AnswerActivity(ACTIVITY);
        server.Answer<ITaskActivityService, ActivityPage<AgentActionView>>(service => service.GetByAgentsAsync(default!, default), new ActivityPage<AgentActionView>([], HasMore: false));

        server.Answer<IAttachmentService, long>(service => service.GetSizeLimitAsync(default), SIZE_LIMIT);
        server.Answer<IAttachmentService, long>(service => service.AddLinkAsync(default!, default), 1L);
        server.Answer<IAttachmentService>(service => service.RemoveAsync(0, default));
        server.Refuse<IAttachmentService>(service => service.GetRunAsync(0, default), Refusal.UnknownAttachment);
        server.Answer<IWizardRoundService, WizardFileView>(service => service.GetFileAsync(0, default), new WizardFileView(null, null, null));
        server.Answer<IWizardRoundService, IReadOnlyList<WizardRoundSummary>>(service => service.GetRoundsAsync(0, default), []);
        server.Answer<IWizardRoundService>(service => service.AnswerAsync(default!, default));
        server.Answer<IWizardRoundService, long>(service => service.FinishAsync(0, default), 2L);
        server.Answer<IWizardRoundService>(service => service.ChangeAskedAsync(default!, default));
        server.Answer<IWizardRoundService>(service => service.CloseAsync(0, default));
        server.Answer<IWizardRoundService>(service => service.ReopenAsync(0, default));
        server.Refuse<IAttachmentTextService>(service => service.GetTextAsync(0, default), Refusal.UnknownAttachment);
        server.Answer<IAttachmentService, IReadOnlyDictionary<long, ScanState>>(service => service.GetBlockedAsync(default!, default), new Dictionary<long, ScanState>());

        server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default), new ReviewRequestOptions([OMAR, SARA], [], [], [], []));
        server.Answer<IReviewService>(service => service.RequestApprovalAsync(default!, default));
        server.Answer<IReviewService>(service => service.ChangeRequestAsync(default!, default));
        server.Answer<IReviewService>(service => service.CancelRequestAsync(0, default));
        server.Answer<IReviewService>(service => service.ResubmitAsync(default!, default));
        server.Answer<IReviewService>(service => service.GiveVerdictAsync(default!, default));
        server.Answer<IReviewService>(service => service.RouteDeliverableAsync(default!, default));
        server.Answer<IReviewService>(service => service.HandAsync(default!, default));
        server.Answer<IReviewService>(service => service.DeclineAsync(default!, default));
        server.Answer<IReviewService, IReadOnlyList<PersonSummary>>(service => service.GetRouteCandidatesAsync(0, 0, default), []);
        server.Answer<IReviewService, IReadOnlyList<PersonSummary>>(service => service.GetHandCandidatesAsync(0, 0, default), []);

        server.Answer<IDecisionRequestService>(service => service.AskAsync(default!, default));
        server.Answer<IDecisionRequestService>(service => service.ChangeAsync(default!, default));
        server.Answer<IDecisionRequestService>(service => service.DecideAsync(default!, default));
        server.Answer<IDecisionRequestService>(service => service.WithdrawAsync(default!, default));
        server.Answer<IDecisionRequestService>(service => service.RouteAsync(default!, default));
        server.Answer<IDecisionRequestService, IReadOnlyList<PersonSummary>>(service => service.GetRouteCandidatesAsync(0, 0, default), []);

        server.Answer<IIntakeService, IntakeQuery, IReadOnlyList<IntakeGroup>>(service => service.GetIntakeAsync(default!, default),
            query => query.TeamId == ART ? INTAKE_GROUPS : throw new RefusedException(Refusal.UnknownTeam));
        server.Answer<IIntakeService, IReadOnlyList<SearchSuggestion>>(service => service.FindOriginalsAsync(default!, default), [new SearchSuggestion(31, "Rig the hero")]);
        server.Answer<IIntakeService>(service => service.AskRequesterAsync(default!, default));
        server.Answer<IIntakeService, StatusChangeResult>(service => service.DeclineAsync(default!, default), StatusChangeResult.NONE);
        server.Answer<IIntakeService, StatusChangeResult>(service => service.MergeAsync(default!, default), StatusChangeResult.NONE);
        server.Answer<IIntakeService, AssignmentChangeResult>(service => service.ForwardAsync(default!, default), AssignmentChangeResult.NONE);
        server.Answer<IIntakeService>(service => service.ClaimAsync(0, default));

        AnswerInbox(server, INBOX_ITEMS);
        server.Answer<IInboxService, IReadOnlyList<InboxItemView>>(service => service.GetSnoozedAsync(default), Array.Empty<InboxItemView>());
        server.Answer<IInboxService, IReadOnlyList<InboxItemView>>(service => service.GetArchivedAsync(default), Array.Empty<InboxItemView>());
        server.Answer<IInboxService>(service => service.MarkQueueSeenAsync(default, default));
        server.Answer<IInboxService>(service => service.SnoozeRowsAsync(default!, default));
        server.Answer<IInboxService>(service => service.ArchiveRowsAsync(default!, default));
        server.Answer<IInboxService>(service => service.MarkSeenAsync(0, default));
        server.Answer<IInboxService>(service => service.MarkItemsSeenAsync(default!, default));
        server.Answer<IInboxService>(service => service.RestoreRowsAsync(default!, default));
    }
}
