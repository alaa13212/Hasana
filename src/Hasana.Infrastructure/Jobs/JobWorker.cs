using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Application.Rules;
using Hasana.Domain.Jobs;
using Hasana.Infrastructure.Import;
using Hasana.Infrastructure.PasswordResets;
using Hasana.Infrastructure.SignIn;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Jobs;

/// <summary>Runs queued jobs in this process, one at a time in each lane: the malware scans, the small copies of pictures, the crawl of Asana, its import, the photos from it, the Rules, the password reset emails and the pictures of the sign-in provider beside all other jobs.</summary>
internal sealed class JobWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<JobWorker> logger) : BackgroundService
{
    private static readonly TimeSpan POLL_INTERVAL = TimeSpan.FromSeconds(1);

    /// <summary>How often the claim on a running job is renewed.</summary>
    private static readonly TimeSpan RENEW_INTERVAL = JobLeases.LEASE / 3;

    /// <summary>The types of job that each have a lane to themselves.</summary>
    private static readonly string[] OWN_LANE_TYPES = [JobRunner<ScanAttachment>.Type, JobRunner<MakeSmallCopy>.Type, JobRunner<CrawlSlice>.Type, JobRunner<ImportSlice>.Type, JobRunner<KeepAsanaPhoto>.Type, JobRunner<RunRules>.Type, JobRunner<SendPasswordReset>.Type, JobRunner<KeepProviderPicture>.Type];

    private static readonly JobLane[] LANES = [new(OWN_LANE_TYPES, true), .. OWN_LANE_TYPES.Select(type => new JobLane([type], false))];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using CancellationTokenSource lanes = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        List<Task> running = new();
        foreach (JobLane lane in LANES)
            running.Add(RunLaneAsync(lane, lanes));

        await Task.WhenAll(running);
    }

    /// <summary>Runs the next due job of the lane; false when none is due.</summary>
    internal async Task<bool> TryRunNextAsync(JobLane lane, CancellationToken stoppingToken)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        IJobLeases leases = scope.ServiceProvider.GetRequiredService<IJobLeases>();
        Job? job = await TryClaimNextAsync(leases, lane, stoppingToken);
        if (job is null)
            return false;

        try
        {
            await RunRenewingAsync(scope.ServiceProvider, job, stoppingToken);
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

    /// <summary>Runs the lane's jobs until <paramref name="lanes" /> is cancelled, which it does itself when it ends.</summary>
    private async Task RunLaneAsync(JobLane lane, CancellationTokenSource lanes)
    {
        try
        {
            while (!lanes.IsCancellationRequested)
            {
                if (!await TryRunNextAsync(lane, lanes.Token))
                    await Task.Delay(POLL_INTERVAL, clock, lanes.Token);
            }
        }
        finally
        {
            await lanes.CancelAsync();
        }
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

    /// <summary>Runs the job, renewing the claim on it until it ends.</summary>
    private async Task RunRenewingAsync(IServiceProvider services, Job job, CancellationToken stoppingToken)
    {
        using CancellationTokenSource done = new();
        Task renewing = RenewAsync(job, done.Token);
        try
        {
            await RunAsync(services, job, stoppingToken);
        }
        finally
        {
            await done.CancelAsync();
            await renewing;
        }
    }

    private async Task RenewAsync(Job job, CancellationToken done)
    {
        while (true)
        {
            try
            {
                await Task.Delay(RENEW_INTERVAL, clock, done);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            try
            {
                await using AsyncServiceScope scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IJobLeases>().RenewAsync(job);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Job worker could not renew the lease on job {JobId} of type {JobType}, which ends at {LeasedUntil}",
                    job.Id, job.Type, job.LeasedUntil);
            }
        }
    }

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
