using System.Linq.Expressions;
using Hasana.Domain.Calendar;

namespace Hasana.Domain.Reviews;

/// <summary>When an ask, or a review with every ask it passed through, was made, was wanted by, ended and was answered, and whether its lateness passed on to others.</summary>
public readonly record struct AskTimes(long Id, DateTimeOffset AskedAt, DateOnly DueDate, DateTimeOffset? EndedAt, DateTimeOffset? AnsweredAt, bool IsPassedOn)
{
    /// <summary>The times of an ask.</summary>
    public static readonly Expression<Func<RoundAsk, AskTimes>> FROM_ASK = ask => new AskTimes(ask.Id, ask.AskedAt, ask.DueDate, ask.EndedAt, ask.AnsweredAt, ask.IsPassedOn);

    /// <summary>The times of a review as <paramref name="asks" />, the asks it passed through, make them: asked when it was first, and due, ended and answered as its last ask was.</summary>
    public static AskTimes Joined(IEnumerable<AskTimes> asks)
    {
        AskTimes[] all = asks.ToArray();
        AskTimes first = all.MinBy(ask => ask.Id);
        return LastOf(all) with { Id = first.Id, AskedAt = first.AskedAt };
    }

    /// <summary>The times of the last of <paramref name="asks" />, those of one review: the one still waited on, else the one that ended last.</summary>
    public static AskTimes LastOf(IEnumerable<AskTimes> asks) =>
        asks.OrderByDescending(ask => ask.EndedAt is null).ThenByDescending(ask => ask.EndedAt).ThenByDescending(ask => ask.Id).First();

    /// <summary>Whether an answer was waited for at <paramref name="moment" />.</summary>
    public bool IsWaitingAt(DateTimeOffset moment) => AskedAt <= moment && (EndedAt is null || EndedAt > moment);

    /// <summary>The working days past the date at <paramref name="moment" /> while it waits, else when it ended; 0 once the lateness passed on to others.</summary>
    public int DaysLateAt(DateTimeOffset moment, WorkingCalendar calendar)
    {
        if (IsWaitingAt(moment))
            return calendar.DaysLate(DueDate, calendar.DayOf(moment));

        return IsPassedOn ? 0 : calendar.DaysLate(DueDate, calendar.DayOf(EndedAt ?? moment));
    }
}
