using Hasana.Application.Activity;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Tests.Extensions;

/// <summary>What the server answers of a task's Activity history.</summary>
internal static class TaskActivityAnswers
{
    /// <summary>The newest page for each part of a task's feed when its Activity history is <paramref name="entries" />, newest first.</summary>
    public static LatestTaskActivity LatestOf(IReadOnlyList<ActivityView> entries) => new(PageOf(entries, FeedMode.Comments), PageOf(entries, FeedMode.Reviews), PageOf(entries, FeedMode.All));

    /// <summary>Answers with a task's Activity history of <paramref name="entries" />, newest first, page by page.</summary>
    public static void AnswerActivity(this FakeRemoteServer server, IReadOnlyList<ActivityView> entries)
    {
        server.Answer<ITaskActivityService, LatestTaskActivity>(service => service.GetLatestActivityAsync(0, default), LatestOf(entries));
        server.Answer<ITaskActivityService, TaskActivityQuery, ActivityPage<ActivityView>>(service => service.GetActivityAsync(default!, default),
            query => PageOf(entries.Where(entry => query.Before is not { } before || entry.At < before.At || (entry.At == before.At && entry.Id < before.EntryId)), query.Mode));
    }

    private static ActivityPage<ActivityView> PageOf(IEnumerable<ActivityView> entries, FeedMode mode)
    {
        ActivityView[] shown = entries.Where(entry => mode switch
        {
            FeedMode.Comments => ActivityKindExtensions.MAIN_KINDS.Contains(entry.Kind) || entry is { Kind: ActivityKind.StatusChanged, To: nameof(WorkStatus.ToDo) or nameof(WorkStatus.InProgress) or nameof(WorkStatus.Done) },
            FeedMode.Reviews => ActivityKindExtensions.REVIEW_KINDS.Contains(entry.Kind),
            _ => true,
        }).ToArray();
        return new ActivityPage<ActivityView>(shown.Take(ActivityQuery.PAGE_SIZE).ToArray(), shown.Length > ActivityQuery.PAGE_SIZE);
    }
}
