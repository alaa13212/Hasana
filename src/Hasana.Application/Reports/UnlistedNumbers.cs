namespace Hasana.Application.Reports;

/// <summary>Which numbers of reviews count only those of people whose figures the reader may not see, and so open nothing.</summary>
public readonly record struct UnlistedNumbers(bool IsAsked, bool IsLate, bool IsAnswered, bool IsWaiting)
{
    /// <summary>Which numbers of <paramref name="asks" /> are so, with those waiting counted at <paramref name="moment" />.</summary>
    public static UnlistedNumbers From(IReadOnlyCollection<CountedAsk> asks, ReportMoment moment)
    {
        return new UnlistedNumbers(IsUnlisted(ReportNumber.Asked), IsUnlisted(ReportNumber.Late), IsUnlisted(ReportNumber.Answered), IsUnlisted(ReportNumber.Waiting));

        bool IsUnlisted(ReportNumber number)
        {
            List<CountedAsk> counted = asks.Where(ask => ask.IsIn(number, moment)).ToList();
            return counted.Count > 0 && counted.All(ask => ask.Asked is null);
        }
    }

    /// <summary>Whether <paramref name="number" /> is so.</summary>
    public bool Holds(ReportNumber number) => number switch
    {
        ReportNumber.Asked => IsAsked,
        ReportNumber.Late => IsLate,
        ReportNumber.Answered => IsAnswered,
        ReportNumber.Waiting => IsWaiting,
        _ => false,
    };
}
