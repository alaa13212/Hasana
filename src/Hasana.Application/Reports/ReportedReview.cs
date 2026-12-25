using Hasana.Domain.Calendar;

namespace Hasana.Application.Reports;

/// <summary>A review or decision a number of a Report counted: who was asked last, when it reached them, and how long they took or it has waited on them, without the days outside the work week.</summary>
/// <param name="DaysLate">How many working days past its date it was answered or is; 0 for one not late.</param>
public sealed record ReportedReview(Reviewer Asked, DateTimeOffset AskedAt, TimeSpan Time, int DaysLate)
{
    /// <summary>Whether an answer is still waited for.</summary>
    public bool IsWaiting { get; init; }

    /// <summary>Whether it was answered; one that neither waits nor was answered ended without an answer.</summary>
    public bool IsAnswered { get; init; }

    /// <summary>What <paramref name="ask" /> was counted for in <paramref name="calendar" />; null for one of a person whose figures the reader may not see.</summary>
    public static ReportedReview? From(CountedAsk ask, WorkingCalendar calendar) => ask.Asked is not { } asked
        ? null
        : new ReportedReview(asked, ask.LastTimes.AskedAt, calendar.TimeOnWorkingDays(ask.LastTimes.AskedAt, ask.Times.AnsweredAt ?? ask.Times.EndedAt ?? calendar.Now), ask.Times.DaysLateAt(calendar.Now, calendar))
        {
            IsWaiting = ask.Times.IsWaitingAt(calendar.Now),
            IsAnswered = ask.Times.AnsweredAt is not null,
        };
}
