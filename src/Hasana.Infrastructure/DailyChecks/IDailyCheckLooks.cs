namespace Hasana.Infrastructure.DailyChecks;

/// <summary>Looks whether Daily checks could post, without posting.</summary>
internal interface IDailyCheckLooks
{
    /// <summary>Asks Slack whether the check with <paramref name="checkId" /> could post in its channel and notes the answer, telling nobody; notes nothing while Daily checks are off, or when Slack does not answer or does not say.</summary>
    Task LookAsync(long checkId, CancellationToken cancellationToken);
}
