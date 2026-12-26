using Hasana.Application.Jobs;
using Hasana.Domain.Jobs;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

[Collection<OrganisationTests>]
public sealed class JobWorkerTests(PostgresContainer postgres)
{
    private static readonly TimeSpan JOB_TIMEOUT = TimeSpan.FromSeconds(30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_job_whose_worker_stopped_mid_run_counts_that_attempt_and_retries_later()
    {
        await using IsolatedDatabase lease = await postgres.TakeIsolatedDatabaseAsync();
        string database = lease.ConnectionString;
        Assert.Equal(ExitCodes.SUCCESS, await HasanaImage.RunAsync(database, MigrateCommand.NAME));
        long crashed = await QueueAsync(database, ClaimedJob(new Greeting("crashed"), attempts: 1));
        GreetingInbox inbox = new() { ShouldFail = true };

        await using (HasanaServer worker = new(database, HasanaServer.Greeting(ProcessRole.Worker, inbox)))
        {
            worker.StartServer();
            Assert.Equal("crashed", await inbox.Received.Task.WaitAsync(JOB_TIMEOUT, Ct));
        }

        Job job = await ReadAsync(database, crashed);
        Assert.Equal(2, job.Attempts);
        Assert.Null(job.LeasedUntil);
        Assert.Equal(HasanaServer.START + JobLeases.RetryDelay(2), job.RunAt);
        Assert.Contains(GreetingHandler.FAILURE, job.LastError);
        Assert.Null(job.FailedAt);
    }

    [Fact]
    public async Task A_job_that_fails_its_last_attempt_is_marked_failed()
    {
        await using IsolatedDatabase lease = await postgres.TakeIsolatedDatabaseAsync();
        string database = lease.ConnectionString;
        long last = await QueueAsync(database, ClaimedJob(new Greeting("last"), attempts: JobLeases.MAX_ATTEMPTS - 1));
        GreetingInbox inbox = new() { ShouldFail = true };

        await using (HasanaServer worker = new(database, HasanaServer.Greeting(ProcessRole.Worker, inbox)))
        {
            worker.StartServer();
            Assert.Equal("last", await inbox.Received.Task.WaitAsync(JOB_TIMEOUT, Ct));
        }

        Job job = await ReadAsync(database, last);
        Assert.Equal(JobLeases.MAX_ATTEMPTS, job.Attempts);
        Assert.Equal(HasanaServer.START, job.FailedAt);
    }

    [Fact]
    public async Task A_job_whose_worker_stopped_on_its_last_attempt_fails_without_running_again()
    {
        await using IsolatedDatabase lease = await postgres.TakeIsolatedDatabaseAsync();
        string database = lease.ConnectionString;
        long abandoned = await QueueAsync(database, ClaimedJob(new Greeting("abandoned"), attempts: JobLeases.MAX_ATTEMPTS));
        long due = await QueueAsync(database, ClaimedJob(new Greeting("due"), attempts: 0));
        GreetingInbox inbox = new();

        await using (HasanaServer worker = new(database, HasanaServer.Greeting(ProcessRole.Worker, inbox)))
        {
            worker.StartServer();
            Assert.Equal("due", await inbox.Received.Task.WaitAsync(JOB_TIMEOUT, Ct));
        }

        Job job = await ReadAsync(database, abandoned);
        Assert.Equal(JobLeases.MAX_ATTEMPTS, job.Attempts);
        Assert.Equal(HasanaServer.START, job.FailedAt);
        await using HasanaDbContext db = TestDatabase.Open(database);
        Assert.False(await db.Jobs.AnyAsync(queued => queued.Id == due, Ct));
    }

    /// <summary>Queues a job as a worker that claimed it <paramref name="attempts" /> times and then stopped would leave it.</summary>
    private static Job ClaimedJob(Greeting greeting, int attempts) => new()
    {
        Type = JobRunner<Greeting>.Type,
        Payload = JobRunner<Greeting>.Serialize(greeting),
        RunAt = HasanaServer.START - JobLeases.LEASE - TimeSpan.FromMinutes(1),
        Attempts = attempts,
        LeasedUntil = attempts == 0 ? null : HasanaServer.START - TimeSpan.FromMinutes(1),
    };

    private static async Task<long> QueueAsync(string database, Job job)
    {
        await using HasanaDbContext db = TestDatabase.Open(database);
        db.Jobs.Add(job);
        await db.SaveChangesAsync(Ct);
        return job.Id;
    }

    private static async Task<Job> ReadAsync(string database, long id)
    {
        await using HasanaDbContext db = TestDatabase.Open(database);
        return await db.Jobs.SingleAsync(job => job.Id == id, Ct);
    }
}
