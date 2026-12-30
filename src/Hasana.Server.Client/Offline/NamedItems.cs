using System.Text.Json;
using Hasana.Application.Activity;
using Hasana.Application.Calendar;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.DeviceCopies;
using Hasana.Application.HomePages;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.MyWork;
using Hasana.Application.Pins;
using Hasana.Application.Projects;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.People;
using Hasana.Domain.Pins;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Offline;

/// <summary>The projects and tasks that stored answers name.</summary>
public static class NamedItems
{
    /// <summary>What an answer names, by the route of its read; a route that is missing may name something its answer tells no id of.</summary>
    public static readonly IReadOnlyDictionary<string, Func<object, CopiedItems?>> NAMED = new Dictionary<string, Func<object, CopiedItems?>>
    {
        [RemoteRoutes.RouteOf(nameof(IMyWorkService), nameof(IMyWorkService.GetMyTasksAsync))] = In<MyTasks>(OfMyTasks),
        [RemoteRoutes.RouteOf(nameof(IInboxService), nameof(IInboxService.GetItemsAsync))] = In<IReadOnlyList<InboxItemView>>(OfInbox),
        [RemoteRoutes.RouteOf(nameof(IInboxService), nameof(IInboxService.GetSnoozedAsync))] = In<IReadOnlyList<InboxItemView>>(OfInbox),
        [RemoteRoutes.RouteOf(nameof(IInboxService), nameof(IInboxService.GetArchivedAsync))] = In<IReadOnlyList<InboxItemView>>(OfInbox),
        [RemoteRoutes.RouteOf(nameof(IIntakeService), nameof(IIntakeService.GetIntakeAsync))] = In<IReadOnlyList<IntakeGroup>>(OfIntake),
        [RemoteRoutes.RouteOf(nameof(IProjectService), nameof(IProjectService.GetActiveProjectsAsync))] = In<IReadOnlyList<ProjectSummary>>(OfProjects),
        [RemoteRoutes.RouteOf(nameof(IProjectService), nameof(IProjectService.GetWorkedProjectsAsync))] = In<IReadOnlyList<ProjectSummary>>(OfProjects),
        [RemoteRoutes.RouteOf(nameof(IPinService), nameof(IPinService.GetPinsAsync))] = In<IReadOnlyList<PinListing>>(OfPins),
        [RemoteRoutes.RouteOf(nameof(IInboxService), nameof(IInboxService.GetQueuesAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(IHomePageService), nameof(IHomePageService.GetArrangementAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(IWorkingCalendarService), nameof(IWorkingCalendarService.GetCalendarSettingsAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(ITeamService), nameof(ITeamService.GetTeamsAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(IProjectService), nameof(IProjectService.GetProjectAsync))] = In<ProjectDetail>(OfProject),
        [RemoteRoutes.RouteOf(nameof(IProjectOverviewService), nameof(IProjectOverviewService.GetOverviewAsync))] = In<ProjectOverview>(OfOverview),
        [RemoteRoutes.RouteOf(nameof(IStatusUpdateService), nameof(IStatusUpdateService.GetStatusUpdatesAsync))] =
            In<StatusUpdateList>(updates => MentionedIn([updates.Latest?.CurrentProgressHtml, updates.Latest?.NextStepsHtml])),
        [RemoteRoutes.RouteOf(nameof(ITaskService), nameof(ITaskService.GetTaskAsync))] = In<TaskDetail>(OfTask),
        [RemoteRoutes.RouteOf(nameof(ITaskService), nameof(ITaskService.GetAssignableAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(ITaskService), nameof(ITaskService.GetDestinationsAsync))] = Nothing,
        [RemoteRoutes.RouteOf(nameof(ICommentService), nameof(ICommentService.GetCommentsAsync))] = In<IReadOnlyList<CommentView>>(comments => MentionedIn(comments.Select(comment => comment.BodyHtml).ToList())),
        [RemoteRoutes.RouteOf(nameof(ITaskActivityService), nameof(ITaskActivityService.GetLatestActivityAsync))] = In<LatestTaskActivity<ActivityView>>(OfActivity),
        [RemoteRoutes.RouteOf(nameof(IRecordedDecisionService), nameof(IRecordedDecisionService.GetForTaskAsync))] =
            In<IReadOnlyList<RecordedDecisionSummary>>(decisions => ListOf(decisions.Select(decision => decision.FirstTask?.Id), decisions.Select(decision => (long?)decision.ProjectId))),
    };

    /// <summary>The projects and tasks that <paramref name="answer" /> to <paramref name="read" /> names; null when it may name something it tells no id of.</summary>
    public static CopiedItems? NamedBy(StoredRead read, object? answer) => answer is null ? null : NAMED.GetValueOrDefault(read.Route)?.Invoke(answer);

    private static Func<object, CopiedItems?> In<TAnswer>(Func<TAnswer, CopiedItems?> named) =>
        answer => named(answer is JsonElement json ? json.Deserialize<TAnswer>(RemoteJson.OPTIONS)! : (TAnswer)answer);

    private static CopiedItems Nothing(object answer) => new();

    private static CopiedItems OfProjects(IReadOnlyList<ProjectSummary> projects) => ListOf([], projects.Select(project => (long?)project.Id));

    private static CopiedItems OfMyTasks(MyTasks listed)
    {
        List<MyTaskRow> rows = listed.YourMove.Concat(listed.WaitingOnOthers).Concat(listed.CompletedThisWeek).ToList();
        return ListOf(rows.SelectMany(row => row.WaitsOn.Select(wait => wait.TaskId).Prepend(row.Task.Id)), rows.Select(row => row.ProjectId));
    }

    /// <summary>The projects pinned and those of pinned views; null with a portfolio pinned, which a copy tells no id of.</summary>
    private static CopiedItems? OfPins(IReadOnlyList<PinListing> pins) =>
        pins.Any(pin => pin.Subject.Kind == PinKind.Portfolio) ? null : ListOf([], pins.Select(pin => pin.Subject.ProjectId ?? pin.ViewOf?.ProjectId));

    private static CopiedItems OfActivity(LatestTaskActivity<ActivityView> latest)
    {
        IReadOnlyList<ActivityView> entries = latest.Each();
        return ListOf(entries.SelectMany(entry => new[] { entry.RelatedTaskId, entry.ReasonTaskId }), entries.Select(entry => entry.ProjectId));
    }

    private static CopiedItems OfProject(ProjectDetail project) =>
        ListOf(project.Sections.SelectMany(section => section.Tasks).Concat(project.Parents.SelectMany(parent => parent.Subtasks)).Concat(project.Dependencies.OutsideTasks).Select(row => (long?)row.Id), []);

    private static CopiedItems OfOverview(ProjectOverview overview)
    {
        List<string?> texts = [overview.DescriptionHtml, .. overview.Decisions.Select(entry => entry.Asked?.Result.Words)];
        List<MilestoneView?> milestones = [overview.Milestones?.Progress.Next, .. overview.Milestones?.Listed ?? []];
        IEnumerable<long?> decided = overview.Decisions.Select(entry => entry.Asked?.TaskId ?? entry.Recorded?.FirstTask?.Id);
        return ListOf([overview.Headline?.Backlog?.Oldest?.TaskId, .. decided, .. milestones.Select(milestone => milestone?.TaskId), .. MentionedItems.TaskIdsIn(texts)],
            [.. overview.Decisions.Select(entry => entry.Asked?.SupersededBy?.ProjectId), .. MentionedItems.ProjectIdsIn(texts)]);
    }

    private static CopiedItems OfTask(TaskDetail task)
    {
        IEnumerable<DecisionRoundView> decisions = (task.DecisionRequests ?? []).SelectMany(request => request.Rounds);
        IEnumerable<VerdictView> verdicts = (task.Review?.Deliverables ?? []).SelectMany(deliverable => deliverable.Rounds).SelectMany(round => round.Verdicts);
        List<string?> texts = [task.DescriptionHtml, .. decisions.SelectMany(round => new[] { round.ContextHtml, round.AnswerHtml }), .. verdicts.Select(verdict => verdict.CommentHtml)];
        IEnumerable<long?> linked = task.Dependencies.BlockingTasks.Concat(task.Dependencies.BlockedTasks).Select(other => other.TaskId).Concat((task.RelatedTasks?.Items ?? []).Select(other => other.Id));
        return ListOf([.. task.Subtasks.Select(subtask => (long?)subtask.Id), .. linked, .. MentionedItems.TaskIdsIn(texts)],
            [.. task.Homes.Select(home => (long?)home.ProjectId), .. (task.DecisionRequests ?? []).Select(request => request.SupersededBy?.ProjectId), .. MentionedItems.ProjectIdsIn(texts)]);
    }

    private static CopiedItems MentionedIn(IReadOnlyCollection<string?> texts) => ListOf(MentionedItems.TaskIdsIn(texts), MentionedItems.ProjectIdsIn(texts));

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
        item is { PortfolioId: null, GoalId: null, ProjectTemplateId: null, TaskTemplateId: null, AccessRequest: null, AboutRuleId: null, Group: not { Subject: not null }, Actor: not { Kind: ActorKind.Rule, IsNamed: true } }
        && (item.Subject is null || item.TaskId is not null || item.ProjectId is not null);

    private static CopiedItems ListOf(IEnumerable<long?> taskIds, IEnumerable<long?> projectIds) =>
        new() { TaskIds = taskIds.OfType<long>().Distinct().ToList(), ProjectIds = projectIds.OfType<long>().Distinct().ToList() };
}
