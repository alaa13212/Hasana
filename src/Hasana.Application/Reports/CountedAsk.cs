using Hasana.Domain.Reviews;

namespace Hasana.Application.Reports;

/// <summary>A review or decision a Report counts once, on the task with <paramref name="TaskId" />.</summary>
/// <param name="Asked">Whom it waited on last, by name; null for a person whose figures the reader may not see.</param>
public readonly record struct CountedAsk(long TaskId, AskTimes Times, Reviewer? Asked)
{
    /// <summary>The times of the last ask alone, which start when the review or decision reached <see cref="Asked" />.</summary>
    public AskTimes LastTimes { get; init; } = Times;

    /// <summary>The review or decision that <paramref name="asks" />, those it passed through, make: asked when it was first, and due, ended and answered as its last ask was.</summary>
    public static CountedAsk Joined(IEnumerable<ReviewerAsk> asks)
    {
        ReviewerAsk[] all = asks.ToArray();
        return LastOf(all) with { Times = AskTimes.Joined(all.Select(ask => ask.Times)) };
    }

    /// <summary>The last of <paramref name="asks" />, those of one review or decision.</summary>
    public static CountedAsk LastOf(IEnumerable<ReviewerAsk> asks)
    {
        ReviewerAsk[] all = asks.ToArray();
        AskTimes last = AskTimes.LastOf(all.Select(ask => ask.Times));
        ReviewerAsk ask = all.First(one => one.Times.Id == last.Id);
        return new CountedAsk(ask.TaskId, last, ask.Asked);
    }

    /// <summary>Whether <paramref name="number" />, one of reviews, counts it, with those waiting counted at <paramref name="moment" />.</summary>
    public bool IsIn(ReportNumber number, ReportMoment moment) => number switch
    {
        ReportNumber.Asked => true,
        ReportNumber.Late => Times.DaysLateAt(moment.Calendar.Now, moment.Calendar) > 0,
        ReportNumber.Answered => Times.AnsweredAt is not null,
        ReportNumber.Waiting => Times.IsWaitingAt(moment.WaitingAt),
        _ => false,
    };
}
