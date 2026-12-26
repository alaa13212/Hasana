using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.MyWork;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Offline;

/// <summary><see cref="IMyTaskCopies" />, one task after the other, for the ones listed first.</summary>
public sealed class MyTaskCopies(
    IDeviceCopies copies,
    IBrowserOffline browser,
    ITaskService tasks,
    ICommentService comments,
    ITaskActivityService activity,
    IRecordedDecisionService decisions) : IMyTaskCopies
{
    /// <summary>How many tasks are stored at most.</summary>
    public const int MOST_TASKS = 50;

    private static readonly string TASK_ROUTE = RemoteRoutes.RouteOf(nameof(ITaskService), nameof(ITaskService.GetTaskAsync));

    public bool IsUnfinished { get; private set; }

    public async Task RefreshAsync(MyTasks listed)
    {
        IsUnfinished = false;
        foreach (long taskId in listed.YourMove.Concat(listed.WaitingOnOthers).Select(row => row.Task.Id).Distinct().Take(MOST_TASKS))
        {
            if (await copies.IsFreshAsync(StoredRead.Find(TASK_ROUTE, [RemoteJson.ToElement(taskId)])!))
                continue;

            if (await browser.IsHiddenAsync())
            {
                IsUnfinished = true;
                return;
            }

            await ReadAsync(taskId);
        }
    }

    /// <summary>Reads what the task pane shows of a task, the task itself last, passing over one that went out of reach since it was listed.</summary>
    private async Task ReadAsync(long taskId)
    {
        try
        {
            await comments.GetCommentsAsync(taskId, CancellationToken.None);
            await activity.GetActivityAsync(taskId, CancellationToken.None);
            await decisions.GetForTaskAsync(taskId, CancellationToken.None);
            await tasks.GetTaskAsync(taskId, CancellationToken.None);
        }
        catch (RefusedException refused) when (refused.Reason != Refusal.NoConnection)
        {
        }
    }
}
