using Hasana.Application.Extensions;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reports;

/// <summary>What became of the reviews and decisions asked in a period.</summary>
public sealed record ReviewFigures
{
    /// <summary>How many were asked.</summary>
    public int Asked { get; init; }

    /// <summary>How many of them were answered late or are late without an answer.</summary>
    public int Late { get; init; }

    /// <summary>The share of those asked that was late; null when none was asked.</summary>
    public double? LateShare => Asked == 0 ? null : (double)Late / Asked;

    /// <summary>The median time to an answer without the days outside the work week; null when none was answered.</summary>
    public TimeSpan? TypicalAnswer { get; init; }

    /// <summary>The median working days the late ones are late by; null when none is late.</summary>
    public double? TypicalDaysLate { get; init; }

    /// <summary>How many still waited for an answer.</summary>
    public int Waiting { get; init; }

    /// <summary>How many of those waiting were late.</summary>
    public int WaitingLate { get; init; }

    /// <summary>The numbers that count only reviews and decisions of people whose figures the reader may not see.</summary>
    public UnlistedNumbers Unlisted { get; init; }

    /// <summary>Whether <paramref name="number" />, one of reviews, counts any that may be listed.</summary>
    public bool Lists(ReportNumber number) => !Unlisted.Holds(number) && number switch
    {
        ReportNumber.Asked => Asked > 0,
        ReportNumber.Late => Late > 0,
        ReportNumber.Answered => TypicalAnswer is not null,
        ReportNumber.Waiting => Waiting > 0,
        _ => false,
    };

    /// <summary>The figures of <paramref name="counted" />, with those waiting counted at <paramref name="moment" />.</summary>
    public static ReviewFigures From(IReadOnlyCollection<CountedAsk> counted, ReportMoment moment)
    {
        List<AskTimes> asks = counted.Select(ask => ask.Times).ToList();
        WorkingCalendar calendar = moment.Calendar;
        double[] daysLate = asks.Select(ask => ask.DaysLateAt(calendar.Now, calendar)).Where(days => days > 0).Select(days => (double)days).ToArray();
        TimeSpan? typicalAnswer = asks.Where(ask => ask.AnsweredAt is not null)
            .Select(ask => calendar.TimeOnWorkingDays(ask.AskedAt, ask.AnsweredAt!.Value).TotalHours)
            .Median()
            .HoursToTime();
        AskTimes[] waiting = asks.Where(ask => ask.IsWaitingAt(moment.WaitingAt)).ToArray();
        return new ReviewFigures
        {
            Asked = asks.Count,
            Late = daysLate.Length,
            TypicalAnswer = typicalAnswer,
            TypicalDaysLate = daysLate.Median(),
            Waiting = waiting.Length,
            WaitingLate = waiting.Count(ask => ask.DaysLateAt(moment.WaitingAt, calendar) > 0),
            Unlisted = UnlistedNumbers.From(counted, moment),
        };
    }
}
