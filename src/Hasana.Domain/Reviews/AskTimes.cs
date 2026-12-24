using System.Linq.Expressions;
using Hasana.Domain.Calendar;

namespace Hasana.Domain.Reviews;

/// <summary>When an ask, or a review with every ask it passed through, was made, was wanted by, ended and was answered, and whether its lateness passed on to others.</summary>
public readonly record struct AskTimes(long Id, DateTimeOffset AskedAt, DateOnly DueDate, DateTimeOffset? EndedAt, DateTimeOffset? AnsweredAt, bool IsPassedOn)
{
    /// <summary>The times of an ask.</summary>
    public static readonly Expression<Func<RoundAsk, AskTimes>> FROM_ASK = ask => new AskTimes(ask.Id, ask.AskedAt, ask.DueDate, ask.EndedAt, ask.AnsweredAt, ask.IsPassedOn);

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
