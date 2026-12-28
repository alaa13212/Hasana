using Hasana.Domain.Activity;

namespace Hasana.Application.Activity;

/// <summary>The newest page of a task's Activity history for each part of its feed.</summary>
/// <param name="BetweenComments">The changes that show between the comments.</param>
/// <param name="Reviews">The changes that are part of a review's back-and-forth.</param>
public sealed record LatestTaskActivity<TEntry>(ActivityPage<TEntry> BetweenComments, ActivityPage<TEntry> Reviews, ActivityPage<TEntry> All) where TEntry : IActivityEntry
{
    /// <summary>The newest changes that <paramref name="mode" /> shows.</summary>
    public ActivityPage<TEntry> PageOf(FeedMode mode) => mode switch
    {
        FeedMode.Comments => BetweenComments,
        FeedMode.Reviews => Reviews,
        FeedMode.All => All,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "No page holds the changes of this mode."),
    };

    /// <summary>Each entry of the pages once.</summary>
    public IReadOnlyList<TEntry> Each() => BetweenComments.Items.Concat(Reviews.Items).Concat(All.Items).DistinctBy(entry => entry.Id).ToList();

    /// <summary>The pages with each entry shown as <paramref name="view" /> makes it.</summary>
    public LatestTaskActivity<TView> As<TView>(Func<TEntry, TView> view) where TView : IActivityEntry => new(BetweenComments.As(view), Reviews.As(view), All.As(view));
}
