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
    ITaskService tasks,
    ICommentService comments,
    ITaskActivityService activity,
    IRecordedDecisionService decisions,
    TimeProvider clock) : IMyTaskCopies
{
    /// <summary>How many tasks are stored at most.</summary>
    public const int MOST_TASKS = 50;

    /// <summary>How old a stored task may get before it is read again.</summary>
    public static readonly TimeSpan FRESH_FOR = TimeSpan.FromHours(1);

    private static readonly string TASK_ROUTE = RemoteRoutes.RouteOf(nameof(ITaskService), nameof(ITaskService.GetTaskAsync));

    public async Task RefreshAsync(MyTasks listed)
    {
        foreach (long taskId in listed.YourMove.Concat(listed.WaitingOnOthers).Select(row => row.Task.Id).Distinct().Take(MOST_TASKS))
        {
            if (!await IsFreshAsync(taskId))
                await ReadAsync(taskId);
        }
    }

    private async Task<bool> IsFreshAsync(long taskId) =>
        await copies.FindAsync(StoredRead.Find(TASK_ROUTE, [RemoteJson.ToElement(taskId)])!) is { } copy && clock.GetUtcNow() - copy.At < FRESH_FOR;

    /// <summary>Reads what the task pane shows of a task, passing over one that went out of reach since it was listed.</summary>
    private async Task ReadAsync(long taskId)
    {
        try
        {
            await tasks.GetTaskAsync(taskId, CancellationToken.None);
            await comments.GetCommentsAsync(taskId, CancellationToken.None);
            await activity.GetActivityAsync(taskId, CancellationToken.None);
            await decisions.GetForTaskAsync(taskId, CancellationToken.None);
        }
        catch (RefusedException refused) when (refused.Reason != Refusal.NoConnection)
        {
        }
    }
}
