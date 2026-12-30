namespace Hasana.Infrastructure.DailyChecks;

/// <summary>The days Daily checks make a report on.</summary>
internal interface IDailyCheckDays
{
    /// <summary>Makes no report today, any more, for each check whose time has passed by the organisation's calendar as saved.</summary>
    Task PassOverAsync(CancellationToken cancellationToken);
}
