using Hasana.Application.Tasks;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Shortcuts;

namespace Hasana.Server.Client.Extensions;

/// <summary>Reads how a task stands for a person.</summary>
public static class TaskStandingReading
{
    /// <summary>Reads the task <paramref name="taskId" /> as it stands for the person <paramref name="personId" />.</summary>
    public static async Task<TaskStanding> ReadStandingAsync(this ITaskService tasks, long taskId, long? personId)
    {
        TaskDetail task = await tasks.GetTaskAsync(taskId, CancellationToken.None);
        return new TaskStanding(task, await AssigneeCandidates.ReadAsync(tasks, task), personId);
    }
}
