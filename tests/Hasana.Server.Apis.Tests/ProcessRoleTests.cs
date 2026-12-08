using System.Net;
using Hasana.Application.About;
using Hasana.Application.Jobs;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

public sealed class ProcessRoleTests(PostgresContainer postgres)
{
    private const string LATEST_SCHEMA = "20261208192906_AddJobs";

    // Longer than the worker's poll interval, so a process that runs jobs would have run one by then.
    private static readonly TimeSpan JOB_PICKUP = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan JOB_TIMEOUT = TimeSpan.FromSeconds(30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_job_queued_on_a_web_server_waits_through_a_restart_and_runs_on_a_worker()
    {
        string database = await postgres.CreateDatabaseAsync();
        GreetingHandler onWeb = new();
        GreetingHandler onWorker = new();

        await using (HasanaServer web = new(database, builder => Configure(builder, "web", onWeb)))
        {
            Assert.Contains("_framework/blazor.webassembly.js", await web.CreateClient().GetStringAsync("/", Ct));
            await using AsyncServiceScope scope = web.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IJobQueue>().EnqueueAsync(new Greeting("web"), Ct);
            await Assert.ThrowsAsync<TimeoutException>(() => onWeb.Received.Task.WaitAsync(JOB_PICKUP, Ct));
        }

        await using HasanaServer worker = new(database, builder => Configure(builder, "worker", onWorker));
        Assert.Equal(HttpStatusCode.NotFound, (await worker.CreateClient().GetAsync("/", Ct)).StatusCode);
        Assert.Equal("web", await onWorker.Received.Task.WaitAsync(JOB_TIMEOUT, Ct));
    }

    [Fact]
    public async Task With_automatic_migration_off_the_migrate_command_brings_the_schema_up()
    {
        string database = await postgres.CreateDatabaseAsync();
        await using HasanaServer server = new(database, builder => builder.UseSetting("Hasana:MigrateOnStart", "false"));
        IAboutService about = server.Api<IAboutService>();
        await Assert.ThrowsAnyAsync<Exception>(() => about.GetAboutAsync(Ct));

        await RunImageCommandAsync("migrate", $"--ConnectionStrings:Hasana={database}");

        Assert.Equal(LATEST_SCHEMA, (await about.GetAboutAsync(Ct)).Schema);
    }

    private static void Configure(IWebHostBuilder builder, string role, GreetingHandler handler)
    {
        builder.UseSetting("Hasana:Role", role);
        builder.ConfigureTestServices(services => services.AddSingleton<IJobHandler<Greeting>>(handler));
    }

    /// <summary>Runs the server as <c>docker run hasana &lt;args&gt;</c> would; the entry point blocks until it exits.</summary>
    private static Task RunImageCommandAsync(params string[] args) =>
        Task.Run(() => typeof(Program).Assembly.EntryPoint!.Invoke(null, [args]), Ct);
}
