namespace Hasana.Infrastructure.DailyChecks;

/// <summary>The days Daily checks make a report on.</summary>
internal interface IDailyCheckDays
{
    /// <summary>Has each check whose time has passed by the organisation's calendar as saved make no report today any more, and each other make one unless its report is settled.</summary>
    Task PassOverAsync(CancellationToken cancellationToken);

    /// <summary>Forgets the Skip dates that have passed.</summary>
    Task DropPassedSkipDatesAsync(CancellationToken cancellationToken);
}
