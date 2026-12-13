using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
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
        foreach (DecisionRequest decision in withdrawal.DecisionRequests.ToList())
        {
            activity.Record(task, new ActivityChange(ActivityKind.DecisionWithdrawn, To: decision.CurrentRound.Question));
            decision.Withdraw(withdrawal.At);
        }
    }

    /// <summary>
    ///     Makes the move a person made by hand: the Work review's rounds end, and the requests the move leaves behind are withdrawn. A task
    ///     that a Work review sent back and that still waits for a decider becomes Awaiting decision instead of another open status.
    /// </summary>
    public static void MoveByHand(this IActivityLog activity, ReviewedTask reviewed, StatusMove move)
    {
        (TaskItem task, TaskReviewState reviews) = reviewed;
        bool isClosing = move.Status.IsClosed();
        bool isNoLongerAwaited = task.Status == WorkStatus.AwaitingDecision;
        reviews.Work?.SetByHand(move.Status, move.At);
        activity.Withdraw(task, new Withdrawal(reviews.DecisionRequests.Where(decision => isClosing ? decision.IsOpen : isNoLongerAwaited && decision.IsWaiting), move.At));
        activity.MoveStatus(task, isClosing || !reviews.IsWaitingForDecision ? move : move with { Status = WorkStatus.AwaitingDecision });
    }

    /// <summary>Gives the task the status its reviews come to; a task that closes keeps no open Decision request.</summary>
    public static void FollowReviews(this IActivityLog activity, ReviewedTask reviewed, DateTimeOffset now)
    {
        (TaskItem task, TaskReviewState reviews) = reviewed;
        activity.MoveStatus(task, new StatusMove(reviews.Status, now));
        if (task.IsClosed)
            activity.Withdraw(task, new Withdrawal(reviews.DecisionRequests.Where(decision => decision.IsOpen), now));
    }

    /// <summary>
    ///     As <see cref="FollowReviews" />, when the reviews no longer come to <paramref name="before" />. Otherwise, a task that awaits a
    ///     decision nobody is asked for takes their status too, or In progress when theirs would close it.
    /// </summary>
    public static void FollowReviewsFrom(this IActivityLog activity, ReviewedTask reviewed, StatusMove before)
    {
        (TaskItem task, TaskReviewState reviews) = reviewed;
        if (reviews.Status != before.Status)
            activity.FollowReviews(reviewed, before.At);
        else if (task.Status == WorkStatus.AwaitingDecision && !reviews.IsWaitingForDecision)
            activity.MoveStatus(task, before with { Status = reviews.Status.IsClosed() ? WorkStatus.InProgress : reviews.Status });
    }
}
