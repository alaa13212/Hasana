using Hasana.Application.Refusals;
using Hasana.Application.Reviews;

namespace Hasana.Server.Client.Extensions;

public static class ReviewServiceExtensions
{
    /// <summary>What the caller may offer when asking for a review of task <paramref name="taskId" />; nothing when they may not ask.</summary>
    public static async Task<ReviewRequestOptions> GetRequestOptionsOrNoneAsync(this IReviewService reviews, long taskId)
    {
        try
        {
            return await reviews.GetRequestOptionsAsync(taskId, CancellationToken.None);
        }
        catch (RefusedException)
        {
            return ReviewRequestOptions.None;
        }
    }
}
