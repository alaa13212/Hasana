using System.Text.Json;
using Hasana.Application.Activity;
using Hasana.Application.Branding;
using Hasana.Application.Calendar;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.HomePages;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Invites;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.PasswordResets;
using Hasana.Application.Pins;
using Hasana.Application.PrivateNotes;
using Hasana.Application.Projects;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Views;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Offline;

/// <summary>The reads whose answers are stored on this device: what My Tasks, a task, the Inbox, the Private notes and a project show.</summary>
internal static class StoredReads
{
    /// <summary>The route that tells who is signed in.</summary>
    public static readonly string STATE = RemoteRoutes.RouteOf(nameof(ISignInService), nameof(ISignInService.GetStateAsync));

    /// <summary>The route that tells how the organisation presents itself.</summary>
    public static readonly string BRANDING = RemoteRoutes.RouteOf(nameof(IOrganisationBrandingService), nameof(IOrganisationBrandingService.GetAsync));

    /// <summary>The routes that may sign another person in.</summary>
    public static readonly IReadOnlySet<string> SIGN_INS = new HashSet<string>
    {
        RemoteRoutes.RouteOf(nameof(ISignInService), nameof(ISignInService.SignInAsync)),
        RemoteRoutes.RouteOf(nameof(ISignInService), nameof(ISignInService.FinishProviderSignInAsync)),
        RemoteRoutes.RouteOf(nameof(ISignInService), nameof(ISignInService.SignInWithAdminSignInLinkAsync)),
        RemoteRoutes.RouteOf(nameof(IInviteService), nameof(IInviteService.AcceptAsync)),
        RemoteRoutes.RouteOf(nameof(IPasswordResetService), nameof(IPasswordResetService.ResetAsync)),
    };

    /// <summary>What an answer is about, by the route of its read.</summary>
    public static readonly IReadOnlyDictionary<string, Func<JsonElement[], LiveItem?>> ABOUT = new Dictionary<string, Func<JsonElement[], LiveItem?>>
    {
        [STATE] = Nothing,
        [BRANDING] = Nothing,
        [RemoteRoutes.RouteOf(nameof(IWorkingCalendarService), nameof(IWorkingCalendarService.GetCalendarSettingsAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(IProjectService), nameof(IProjectService.GetActiveProjectsAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(IProjectService), nameof(IProjectService.GetWorkedProjectsAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(IPinService), nameof(IPinService.GetPinsAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(IMyWorkService), nameof(IMyWorkService.GetMyTasksAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(IInboxService), nameof(IInboxService.GetQueuesAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(IInboxService), nameof(IInboxService.GetItemsAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(IInboxService), nameof(IInboxService.GetSnoozedAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(IInboxService), nameof(IInboxService.GetArchivedAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(IIntakeService), nameof(IIntakeService.GetIntakeAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(ITeamService), nameof(ITeamService.GetTeamsAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(IHomePageService), nameof(IHomePageService.GetArrangementAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(IPrivateNoteService), nameof(IPrivateNoteService.GetNotesAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(IPrivateNoteService), nameof(IPrivateNoteService.GetNoteAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(ISavedViewService), nameof(ISavedViewService.GetDefaultAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(ISavedViewService), nameof(ISavedViewService.GetViewsAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(IProjectService), nameof(IProjectService.GetProjectAsync))] = arguments => new LiveItem(LiveItemKind.Project, arguments[0].Deserialize<ProjectQuery>(RemoteJson.OPTIONS)!.ProjectId),
        [RemoteRoutes.RouteOf(nameof(IProjectOverviewService), nameof(IProjectOverviewService.GetOverviewAsync))] = Project,
        [RemoteRoutes.RouteOf(nameof(IStatusUpdateService), nameof(IStatusUpdateService.GetStatusUpdatesAsync))] = Project,
        [RemoteRoutes.RouteOf(nameof(ITaskService), nameof(ITaskService.GetTaskAsync))] = Task,
        [RemoteRoutes.RouteOf(nameof(ITaskService), nameof(ITaskService.GetAssignableAsync))] = Task,
        [RemoteRoutes.RouteOf(nameof(ITaskService), nameof(ITaskService.GetDestinationsAsync))] = Task,
        [RemoteRoutes.RouteOf(nameof(ICommentService), nameof(ICommentService.GetCommentsAsync))] = Task,
        [RemoteRoutes.RouteOf(nameof(ITaskActivityService), nameof(ITaskActivityService.GetLatestActivityAsync))] = Task,
        [RemoteRoutes.RouteOf(nameof(IRecordedDecisionService), nameof(IRecordedDecisionService.GetForTaskAsync))] = Task,
    };

    private static LiveItem? Nothing(JsonElement[] arguments) => null;

    private static LiveItem? Project(JsonElement[] arguments) => new LiveItem(LiveItemKind.Project, arguments[0].GetInt64());

    private static LiveItem? Task(JsonElement[] arguments) => new LiveItem(LiveItemKind.Task, arguments[0].GetInt64());
}
