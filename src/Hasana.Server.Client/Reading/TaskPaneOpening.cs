using System.Text.Json;
using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Drafts;
using Hasana.Application.Projects;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Drafts;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Reading;

internal sealed class TaskPaneOpening(ITaskPaneService panes, IEarlyAnswers early) : ITaskPaneOpening
{
    private static readonly string TASK = RemoteRoutes.RouteOf(nameof(ITaskService), nameof(ITaskService.GetTaskAsync));
    private static readonly string ROW_RIGHTS = RemoteRoutes.RouteOf(nameof(ITaskService), nameof(ITaskService.GetRowRightsAsync));

    public void Begin(TaskPaneQuery query)
    {
        EarlyBatch batch = early.Start();
        Task<TaskPaneReading> reading = ReadAsync(query, batch);
        reading.ContinueWith(failed => failed.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);

        JsonElement[] task = [RemoteJson.ToElement(query.TaskId)];
        TaskTagQuery tags = new() { TaskId = query.TaskId, OpenedFromProjectId = query.OpenedFromProjectId };
        Offer(new EarlyRead(TASK, task), pane => pane.Task);
        Offer(new EarlyRead(RemoteRoutes.RouteOf(nameof(ITaskService), nameof(ITaskService.GetAssignableAsync)), task), pane => pane.Assignable);
        Offer(new EarlyRead(RemoteRoutes.RouteOf(nameof(ITaskService), nameof(ITaskService.GetDestinationsAsync)), task), pane => pane.Destinations);
        Offer(new EarlyRead(RemoteRoutes.RouteOf(nameof(ITaskService), nameof(ITaskService.GetRecentAssigneesAsync)), [.. task, RemoteJson.ToElement(false)]), pane => pane.RecentAssignees);
        Offer(new EarlyRead(RemoteRoutes.RouteOf(nameof(IReviewService), nameof(IReviewService.GetRequestOptionsAsync)), task), pane => pane.RequestOptions);
        Offer(new EarlyRead(RemoteRoutes.RouteOf(nameof(ITagService), nameof(ITagService.GetTaskTagChoicesAsync)), RemoteJson.ToElement(tags)), pane => pane.TagChoices);
        Offer(new EarlyRead(RemoteRoutes.RouteOf(nameof(IProjectService), nameof(IProjectService.GetActiveProjectsAsync))), pane => pane.Projects);
        Offer(new EarlyRead(RemoteRoutes.RouteOf(nameof(IRecordedDecisionService), nameof(IRecordedDecisionService.GetForTaskAsync)), task), pane => pane.RecordedDecisions);
        Offer(new EarlyRead(RemoteRoutes.RouteOf(nameof(ICommentService), nameof(ICommentService.GetCommentsAsync)), task), pane => pane.Comments);
        Offer(new EarlyRead(RemoteRoutes.RouteOf(nameof(ITaskActivityService), nameof(ITaskActivityService.GetActivityAsync)), task), pane => pane.Activity);
        Offer(new EarlyRead(RemoteRoutes.RouteOf(nameof(IDraftService), nameof(IDraftService.GetDraftAsync)), RemoteJson.ToElement(DraftPlace.OfComment(query.TaskId))), pane => pane.Draft);

        void Offer(EarlyRead read, Func<TaskPaneReading, object?> part) => batch.Offer(read, async () => part(await reading));
    }

    public void Forget() => early.Forget();

    /// <summary>Reads what <paramref name="query" /> asks for, and offers the task above in <paramref name="batch" /> and the rights to its subtasks before anyone learns of them.</summary>
    private async Task<TaskPaneReading> ReadAsync(TaskPaneQuery query, EarlyBatch batch)
    {
        TaskPaneReading pane = await panes.GetPaneAsync(query, CancellationToken.None);
        if (pane.Parent is { } parent)
            batch.Offer(new EarlyRead(TASK, RemoteJson.ToElement(parent.Id)), () => Task.FromResult<object?>(parent));

        if (pane.SubtaskRights is { } rights)
            batch.Offer(new EarlyRead(ROW_RIGHTS, RemoteJson.ToElement(TaskRowRightsQuery.OfSubtasks(pane.Task))), () => Task.FromResult<object?>(rights));

        return pane;
    }
}
