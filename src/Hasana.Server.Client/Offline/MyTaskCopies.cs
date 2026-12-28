using System.Runtime.InteropServices;
using System.Text.Json;
using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.DeviceCopies;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.Tasks;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Offline;

/// <summary><see cref="IMyTaskCopies" />, some tasks at a time, for the ones listed first. The answers are stored as they came, without being read into objects.</summary>
public sealed class MyTaskCopies(IDeviceCopies copies, IBrowserOffline browser, IRemoteServiceInvoker server) : IMyTaskCopies
{
    /// <summary>How many tasks are stored at most.</summary>
    public const int MOST_TASKS = 50;

    private static readonly string TASKS_ROUTE = RemoteRoutes.RouteOf(nameof(IDeviceCopyService), nameof(IDeviceCopyService.GetTasksAsync));
    private static readonly string TASK_ROUTE = RemoteRoutes.RouteOf(nameof(ITaskService), nameof(ITaskService.GetTaskAsync));

    /// <summary>The route that each part of a task is read by, the task itself last.</summary>
    private static readonly (string Route, string Part)[] PARTS =
    [
        (RemoteRoutes.RouteOf(nameof(ICommentService), nameof(ICommentService.GetCommentsAsync)), NameOf(nameof(CopiedTask.Comments))),
        (RemoteRoutes.RouteOf(nameof(ITaskActivityService), nameof(ITaskActivityService.GetLatestActivityAsync)), NameOf(nameof(CopiedTask.Activity))),
        (RemoteRoutes.RouteOf(nameof(IRecordedDecisionService), nameof(IRecordedDecisionService.GetForTaskAsync)), NameOf(nameof(CopiedTask.RecordedDecisions))),
        (TASK_ROUTE, NameOf(nameof(CopiedTask.Task))),
    ];

    public bool IsUnfinished { get; private set; }

    public async Task RefreshAsync(MyTasks listed)
    {
        IsUnfinished = false;
        List<long> stale = [];
        foreach (long taskId in listed.YourMove.Concat(listed.WaitingOnOthers).Select(row => row.Task.Id).Distinct().Take(MOST_TASKS))
        {
            if (!await copies.IsFreshAsync(ReadOf(TASK_ROUTE, taskId)))
                stale.Add(taskId);
        }

        foreach (long[] taskIds in stale.Chunk(CopiedTasksQuery.MAX_COUNT))
        {
            if (await browser.IsHiddenAsync())
            {
                IsUnfinished = true;
                return;
            }

            await StoreAsync(taskIds);
        }
    }

    /// <summary>Stores what the task pane shows of each of the tasks, and removes the copies of those that went out of reach since they were listed.</summary>
    private async Task StoreAsync(long[] taskIds)
    {
        int clearCount = copies.ClearCount;
        JsonElement tasks = await server.InvokeAsync<JsonElement>(TASKS_ROUTE, [RemoteJson.ToElement(new CopiedTasksQuery { TaskIds = [.. taskIds] })], CancellationToken.None);
        HashSet<long> gone = [.. taskIds];
        foreach (JsonElement task in tasks.EnumerateArray())
        {
            long taskId = task.GetProperty(NameOf(nameof(CopiedTask.Task))).GetProperty(NameOf(nameof(TaskDetail.Id))).GetInt64();
            gone.Remove(taskId);
            foreach ((string route, string part) in PARTS)
            {
                if (clearCount != copies.ClearCount)
                    return;

                StoredRead read = ReadOf(route, taskId);
                JsonElement answer = task.GetProperty(part);
                await copies.KeepAsync(read, new StoredAnswer(JsonMarshal.GetRawUtf8Value(answer).ToArray(), NamedItems.NamedBy(read, answer)));
            }
        }

        await copies.ForgetAboutAsync(gone.Select(taskId => new LiveItem(LiveItemKind.Task, taskId)).ToList());
    }

    private static StoredRead ReadOf(string route, long taskId) => StoredRead.Find(route, [RemoteJson.ToElement(taskId)])!;

    /// <summary>What <paramref name="property" /> is called in an answer.</summary>
    private static string NameOf(string property) => JsonNamingPolicy.CamelCase.ConvertName(property);
}
