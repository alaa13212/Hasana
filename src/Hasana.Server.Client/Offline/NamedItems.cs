using System.Text.Json;
using Hasana.Application.Calendar;
using Hasana.Application.DeviceCopies;
using Hasana.Application.HomePages;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.Teams;
using Hasana.Domain.People;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Offline;

/// <summary>The projects and tasks named by stored answers that are about neither one project nor one task.</summary>
internal static class NamedItems
{
    /// <summary>What an answer names, by the route of its read; a route that is missing may name something its answer tells no id of.</summary>
    private static readonly IReadOnlyDictionary<string, Func<object, CopiedItems?>> NAMED = new Dictionary<string, Func<object, CopiedItems?>>
    {
        [RemoteRoutes.RouteOf(nameof(IMyWorkService), nameof(IMyWorkService.GetMyTasksAsync))] = In<MyTasks>(OfMyTasks),
        [RemoteRoutes.RouteOf(nameof(IInboxService), nameof(IInboxService.GetItemsAsync))] = In<IReadOnlyList<InboxItemView>>(OfInbox),
        [RemoteRoutes.RouteOf(nameof(IInboxService), nameof(IInboxService.GetSnoozedAsync))] = In<IReadOnlyList<InboxItemView>>(OfInbox),
        [RemoteRoutes.RouteOf(nameof(IInboxService), nameof(IInboxService.GetArchivedAsync))] = In<IReadOnlyList<InboxItemView>>(OfInbox),
        [RemoteRoutes.RouteOf(nameof(IIntakeService), nameof(IIntakeService.GetIntakeAsync))] = In<IReadOnlyList<IntakeGroup>>(OfIntake),
        [RemoteRoutes.RouteOf(nameof(IProjectService), nameof(IProjectService.GetActiveProjectsAsync))] =
            In<IReadOnlyList<ProjectSummary>>(projects => ListOf([], projects.Select(project => (long?)project.Id))),
        [RemoteRoutes.RouteOf(nameof(IInboxService), nameof(IInboxService.GetQueuesAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(IHomePageService), nameof(IHomePageService.GetArrangementAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(IWorkingCalendarService), nameof(IWorkingCalendarService.GetCalendarSettingsAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(ITeamService), nameof(ITeamService.GetTeamsAsync))] = Nothing,
    };

    /// <summary>The projects and tasks that <paramref name="answer" /> to <paramref name="read" /> names; null when it may name something it tells no id of.</summary>
    public static CopiedItems? NamedBy(StoredRead read, object? answer) => answer is null ? null : NAMED.GetValueOrDefault(read.Route)?.Invoke(answer);

    private static Func<object, CopiedItems?> In<TAnswer>(Func<TAnswer, CopiedItems?> named) =>
        answer => named(answer is JsonElement json ? json.Deserialize<TAnswer>(RemoteJson.OPTIONS)! : (TAnswer)answer);

    private static CopiedItems Nothing(object answer) => new();

    private static CopiedItems OfMyTasks(MyTasks listed)
    {
        List<MyTaskRow> rows = listed.YourMove.Concat(listed.WaitingOnOthers).Concat(listed.CompletedThisWeek).ToList();
        return ListOf(rows.SelectMany(row => row.WaitsOn.Select(wait => wait.TaskId).Prepend(row.Task.Id)), rows.Select(row => row.ProjectId));
    }

    private static CopiedItems OfIntake(IReadOnlyList<IntakeGroup> groups) =>
        new()
        {
            TaskIds = groups.SelectMany(group => group.Tasks.Select(task => task.Id).Concat(group.ToReassign.Select(task => task.Id))).Distinct().ToList(),
            TriagedTeamIds = groups.Where(group => group.Members is { Count: > 0 }).Select(group => group.TeamId).ToList(),
        };

    private static CopiedItems? OfInbox(IReadOnlyList<InboxItemView> items) =>
        items.All(NamesOnlyByIds) ? ListOf(items.Select(item => item.TaskId), items.SelectMany(item => new[] { item.ProjectId, item.TaskProjectId })) : null;

    /// <summary>Whether <paramref name="item" /> tells the id of everything it names that not everybody may read, each a project or a task.</summary>
    private static bool NamesOnlyByIds(InboxItemView item) =>
        item is { PortfolioId: null, GoalId: null, AccessRequest: null, AboutRuleId: null, Group: not { Subject: not null }, Actor: not { Kind: ActorKind.Rule, IsNamed: true } }
        && (item.Subject is null || item.TaskId is not null || item.ProjectId is not null);

    private static CopiedItems ListOf(IEnumerable<long?> taskIds, IEnumerable<long?> projectIds) =>
        new() { TaskIds = taskIds.OfType<long>().Distinct().ToList(), ProjectIds = projectIds.OfType<long>().Distinct().ToList() };
}
