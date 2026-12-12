using Hasana.Domain.Activity;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Reviews;

namespace Hasana.Infrastructure.Extensions;

internal static class ReviewStatusExtensions
{
    /// <summary>Makes <paramref name="withdrawal" /> on <paramref name="task" />, recording each request in its history.</summary>
    public static void Withdraw(this IActivityLog activity, TaskItem task, Withdrawal withdrawal)
    {
        foreach (DecisionRequest decision in withdrawal.Decisions.ToList())
        {
            activity.Record(task, new ActivityChange(ActivityKind.DecisionWithdrawn, To: decision.CurrentRound.Question));
            decision.Withdraw(withdrawal.At);
        }
    }

    /// <summary>Gives the task the status its reviews come to; a task that closes keeps no open Decision request.</summary>
    public static void FollowReviews(this IActivityLog activity, ReviewedTask reviewed, DateTimeOffset now)
    {
        (TaskItem task, TaskReviewState reviews) = reviewed;
        activity.MoveStatus(task, new StatusMove(reviews.Status, now));
        if (task.IsClosed)
            activity.Withdraw(task, new Withdrawal(reviews.Decisions.Where(decision => decision.IsOpen), now));
    }

    /// <summary>
    ///     As <see cref="FollowReviews" />, when the reviews no longer come to <paramref name="before" />, or the task awaits a decision
    ///     nobody is asked for.
    /// </summary>
    public static void FollowReviewsFrom(this IActivityLog activity, ReviewedTask reviewed, StatusMove before)
    {
        (TaskItem task, TaskReviewState reviews) = reviewed;
        bool isNothingAwaited = task.Status == WorkStatus.AwaitingDecision && !reviews.IsWaitingForDecision;
        if (reviews.Status != before.Status || isNothingAwaited)
            activity.FollowReviews(reviewed, before.At);
    }
}
