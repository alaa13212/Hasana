using Hasana.Application.Activity;
using Hasana.Application.Goals;
using Hasana.Application.Projects;
using Hasana.Domain.Activity;

namespace Hasana.Server.Apis.Tests.Extensions;

/// <summary>Reads items' own changes across their pages.</summary>
internal static class ActivityCalls
{
    /// <summary>Every entry of the project's Project activity, newest first.</summary>
    public static Task<IReadOnlyList<ProjectActivityView>> GetActivityAsync(this IProjectOverviewService overviews, long projectId, CancellationToken cancellationToken) =>
        ReadAllAsync(before => overviews.GetActivityAsync(new ActivityQuery { ItemId = projectId, Before = before }, cancellationToken));

    /// <summary>Every entry of the goal's Goal activity, newest first.</summary>
    public static Task<IReadOnlyList<GoalActivityView>> GetActivityAsync(this IGoalService goals, long goalId, CancellationToken cancellationToken) =>
        ReadAllAsync(before => goals.GetActivityAsync(new ActivityQuery { ItemId = goalId, Before = before }, cancellationToken));

    /// <summary>Every entry of the task's Activity history, newest first.</summary>
    public static Task<IReadOnlyList<ActivityView>> GetActivityAsync(this ITaskActivityService activity, long taskId, CancellationToken cancellationToken) =>
        ReadAllAsync(before => activity.GetActivityAsync(new TaskActivityQuery { ItemId = taskId, Mode = FeedMode.All, Before = before }, cancellationToken));

    private static async Task<IReadOnlyList<TEntry>> ReadAllAsync<TEntry>(Func<ActivityPlace?, Task<ActivityPage<TEntry>>> readPage) where TEntry : IActivityEntry
    {
        ActivityPage<TEntry> read = await readPage(null);
        while (read.HasMore)
            read = read.Then(await readPage(ActivityPlace.Of(read.Items[^1])));

        return read.Items;
    }
}
