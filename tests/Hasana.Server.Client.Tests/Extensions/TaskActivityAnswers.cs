using Hasana.Application.Activity;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Tests.Extensions;

/// <summary>What the server answers of a task's Activity history.</summary>
internal static class TaskActivityAnswers
{
    /// <summary>The newest page for each part of a task's feed when its Activity history is <paramref name="entries" />, newest first.</summary>
    public static LatestTaskActivity<ActivityView> LatestOf(IReadOnlyList<ActivityView> entries) => new(NewestOf(entries, FeedMode.Comments), NewestOf(entries, FeedMode.Reviews), NewestOf(entries, FeedMode.All));

    /// <summary>Answers with a task's Activity history of <paramref name="entries" />, newest first, page by page.</summary>
    public static void AnswerActivity(this FakeRemoteServer server, IReadOnlyList<ActivityView> entries)
    {
        server.Answer<ITaskActivityService, LatestTaskActivity<ActivityView>>(service => service.GetLatestActivityAsync(0, default), LatestOf(entries));
        server.Answer<ITaskActivityService, TaskActivityQuery, ActivityPage<ActivityView>>(service => service.GetActivityAsync(default!, default),
            query => PageOf(entries, query));
    }

    private static ActivityPage<ActivityView> NewestOf(IReadOnlyList<ActivityView> entries, FeedMode mode) => PageOf(entries, new TaskActivityQuery { Mode = mode });

    private static ActivityPage<ActivityView> PageOf(IReadOnlyList<ActivityView> entries, TaskActivityQuery query)
    {
        ActivityView[] shown = entries.Where(entry => query.Before is not { } before || entry.At < before.At || (entry.At == before.At && entry.Id < before.EntryId)).Where(entry => query.Mode switch
        {
            FeedMode.Comments => ActivityKindExtensions.MAIN_KINDS.Contains(entry.Kind) || entry is { Kind: ActivityKind.StatusChanged, To: nameof(WorkStatus.ToDo) or nameof(WorkStatus.InProgress) or nameof(WorkStatus.Done) },
            FeedMode.Reviews => ActivityKindExtensions.REVIEW_KINDS.Contains(entry.Kind),
            _ => true,
        }).ToArray();
        int size = Math.Clamp(shown.Count(entry => entry.At >= query.BackTo), ActivityQuery.PAGE_SIZE, ActivityQuery.LONGEST_PAGE_SIZE);
        return new ActivityPage<ActivityView>(shown.Take(size).ToArray(), shown.Length > size);
    }
}
