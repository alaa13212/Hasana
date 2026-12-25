using System.Diagnostics;
using Hasana.Application.Attachments;
using Hasana.Application.Database;
using Hasana.Application.Jobs;
using Hasana.Application.SignIn;
using Hasana.Domain.Jobs;
using Hasana.Infrastructure.DependencyInjection;
using Hasana.Infrastructure.GitHub;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Demo.Seeding;

/// <summary>Hasana's own services on a database being filled, with a clock and a signed-in person the seeding sets.</summary>
internal sealed class DemoStage : IAsyncDisposable
{
    private const string CONNECTION_KEY = "ConnectionStrings:Hasana";

    /// <summary>The day before the reset from which Hasana's daily checks run, for the reminders and goal values they leave.</summary>
    private const int CHECKED_DAYS = 100;

    /// <summary>For how many days before the reset people have not looked at their Inbox.</summary>
    private const int UNSEEN_DAYS = 3;

    /// <summary>The jobs that wait for the site to run: they read files, not the demo's clock.</summary>
    private static readonly JobLane JOBS = new([JobRunner<ScanAttachment>.Type, JobRunner<MakeSmallCopy>.Type], true);

    private readonly DemoClock _clock = new();
    private readonly DemoActor _actor = new();
    private readonly IHost _host;
    private readonly IReadOnlyList<PeriodicWorkerBase> _checks;
    private DateOnly _checkedOn;

    public DemoStage(string connectionString, ILoggerFactory loggers)
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder();
        builder.Configuration[CONNECTION_KEY] = connectionString;
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton(loggers);
        builder.Services.AddSingleton<TimeProvider>(_clock);
        builder.Services.AddSingleton(_actor);
        builder.Services.AddScoped<ICurrentSession, DemoSession>();
        builder.Services.AddInfrastructure(builder.Configuration, shouldRunJobs: true);
        _host = builder.Build();
        _checks = _host.Services.GetServices<IHostedService>().OfType<PeriodicWorkerBase>().Where(check => check is not PullRequestPollWorker).ToList();
    }

    /// <summary>Sets up the database's tables.</summary>
    public async Task PrepareAsync(CancellationToken cancellationToken)
    {
        _clock.Now = TimeProvider.System.GetUtcNow();
        await using AsyncServiceScope scope = _host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IDatabaseMigrator>().MigrateAsync(cancellationToken);
    }

    /// <summary>Does <paramref name="scene" /> at its moment as its person, with the checks and jobs Hasana would have run by then.</summary>
    public async Task PlayAsync(DemoScene scene, CancellationToken cancellationToken)
    {
        DateOnly day = DateOnly.FromDateTime(scene.At.UtcDateTime);
        if (day > _checkedOn)
        {
            _checkedOn = day;
            await CheckAsync(scene.At, cancellationToken);
        }

        _clock.Now = scene.At;
        _actor.PersonId = scene.PersonId();
        try
        {
            await using AsyncServiceScope scope = _host.Services.CreateAsyncScope();
            await scene.Act(scope.ServiceProvider);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException($"The demo could not {scene.What}: {exception.Message}", exception);
        }

        await RunJobsAsync(cancellationToken);
    }

    /// <summary>Marks what reached the Inboxes before the last few days as seen, as people who use Hasana daily have.</summary>
    public async Task ReadInboxesAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset seenUntil = TimeProvider.System.GetUtcNow().AddDays(-UNSEEN_DAYS);
        await using AsyncServiceScope scope = _host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<HasanaDbContext>().InboxItems.Where(item => item.CreatedAt < seenUntil)
            .ExecuteUpdateAsync(items => items.SetProperty(item => item.SeenAt, item => item.CreatedAt), cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        _host.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <summary>Runs Hasana's periodic checks as of <paramref name="moment" />, once the reset is near enough for them to matter.</summary>
    private async Task CheckAsync(DateTimeOffset moment, CancellationToken cancellationToken)
    {
        if (TimeProvider.System.GetUtcNow() - moment > TimeSpan.FromDays(CHECKED_DAYS))
            return;

        _clock.Now = moment;
        _actor.PersonId = null;
        foreach (PeriodicWorkerBase check in _checks)
            await check.CheckOnceAsync(cancellationToken);

        await RunJobsAsync(cancellationToken);
    }

    private async Task RunJobsAsync(CancellationToken cancellationToken)
    {
        _actor.PersonId = null;
        while (true)
        {
            await using AsyncServiceScope scope = _host.Services.CreateAsyncScope();
            IJobLeases leases = scope.ServiceProvider.GetRequiredService<IJobLeases>();
            if (await leases.ClaimNextAsync(JOBS, cancellationToken) is not { } job)
                return;

            await RunAsync(scope.ServiceProvider, job, cancellationToken);
            await leases.CompleteAsync(job);
        }
    }

    private static Task RunAsync(IServiceProvider services, Job job, CancellationToken cancellationToken) =>
        (services.GetKeyedService<IJobRunner>(job.Type) ?? throw new UnreachableException($"No handler is registered for job type {job.Type}.")).RunAsync(job.Payload, cancellationToken);
}

/// <summary>One thing that happened in the demo's past.</summary>
/// <param name="PersonId">Reads the id of the person who did it, known once they exist.</param>
/// <param name="What">What happened, to say which one failed.</param>
internal sealed record DemoScene(DateTimeOffset At, int Order, Func<long?> PersonId, string What, Func<IServiceProvider, Task> Act);
