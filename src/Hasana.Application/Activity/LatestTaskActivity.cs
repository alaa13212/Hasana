namespace Hasana.Application.Activity;

/// <summary>The newest page of a task's Activity history for each part of its feed.</summary>
/// <param name="Main">The changes that show between the comments.</param>
/// <param name="Reviews">The changes that are part of a review's back-and-forth.</param>
public sealed record LatestTaskActivity(ActivityPage<ActivityView> Main, ActivityPage<ActivityView> Reviews, ActivityPage<ActivityView> All)
{
    /// <summary>The newest changes that <paramref name="mode" /> shows.</summary>
    public ActivityPage<ActivityView> PageOf(FeedMode mode) => mode switch
    {
        FeedMode.Comments => Main,
        FeedMode.Reviews => Reviews,
        FeedMode.All => All,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "No page holds the changes of this mode."),
    };
}
