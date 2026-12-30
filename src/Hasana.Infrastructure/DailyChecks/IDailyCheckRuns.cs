namespace Hasana.Infrastructure.DailyChecks;

/// <summary>Makes the reports of Daily checks and posts them.</summary>
internal interface IDailyCheckRuns
{
    /// <summary>The ids of the checks whose report is to be made now.</summary>
    Task<IReadOnlyList<long>> ReadDueAsync(CancellationToken cancellationToken);

    /// <summary>Posts today's report of the check with <paramref name="checkId" />, or what is left of it, unless it is not due or another process makes it; after trouble that passes it is due again later.</summary>
    Task RunAsync(long checkId, CancellationToken cancellationToken);
}
