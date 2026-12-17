using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Domain.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Jobs;

/// <summary>Runs queued jobs in this process, one at a time in each lane: the malware scans beside all other jobs.</summary>
internal sealed class JobWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<JobWorker> logger) : BackgroundService
{
    private static readonly TimeSpan POLL_INTERVAL = TimeSpan.FromSeconds(1);

    private static readonly JobLane SCAN_LANE = new(JobRunner<ScanAttachment>.Type, false);

    private static readonly JobLane MAIN_LANE = SCAN_LANE with { IsExcluding = true };

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(RunLaneAsync(MAIN_LANE, stoppingToken), RunLaneAsync(SCAN_LANE, stoppingToken));

    private async Task RunLaneAsync(JobLane lane, CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            if (!await TryRunNextAsync(lane, stoppingToken))
                await Task.Delay(POLL_INTERVAL, clock, stoppingToken);
        }
    }

    private async Task<bool> TryRunNextAsync(JobLane lane, CancellationToken stoppingToken)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        IJobLeases leases = scope.ServiceProvider.GetRequiredService<IJobLeases>();
        Job? job = await TryClaimNextAsync(leases, lane, stoppingToken);
        if (job is null)
            return false;

        try
        {
            await RunAsync(scope.ServiceProvider, job, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            await TryRecordAsync(job, () => leases.ReleaseAsync(job));
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Job {JobId} of type {JobType} failed on attempt {Attempt} of {MaxAttempts}",
                job.Id, job.Type, job.Attempts, JobLeases.MAX_ATTEMPTS);
            await TryRecordAsync(job, () => leases.RecordFailureAsync(job, exception));
            return true;
        }

        await TryRecordAsync(job, () => leases.CompleteAsync(job));
        return true;
    }

    private async Task<Job?> TryClaimNextAsync(IJobLeases leases, JobLane lane, CancellationToken stoppingToken)
    {
        try
        {
            return await leases.ClaimNextAsync(lane, stoppingToken);
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Job worker could not reach the job queue; retrying in {Interval}", POLL_INTERVAL);
            return null;
        }
    }

    private static Task RunAsync(IServiceProvider services, Job job, CancellationToken stoppingToken) =>
        (services.GetKeyedService<IJobRunner>(job.Type)
         ?? throw new InvalidOperationException($"No handler is registered for job type {job.Type}."))
        .RunAsync(job.Payload, stoppingToken);

    private async Task TryRecordAsync(Job job, Func<Task> record)
    {
        try
        {
            await record();
        }
        catch (Exception exception)
        {
            logger.LogError(exception,
                "Job worker could not record how job {JobId} of type {JobType} ended; it runs again when its lease expires at {LeasedUntil}",
                job.Id, job.Type, job.LeasedUntil);
        }
    }
}
