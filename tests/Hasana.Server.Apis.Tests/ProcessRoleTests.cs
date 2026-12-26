using System.Net;
using Hasana.Application.Jobs;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Jobs;
using Hasana.RemoteService;
using Hasana.RemoteService.Server;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Hasana.Server.Apis.Tests;

public sealed class ProcessRoleTests(PostgresContainer postgres)
{
    private static readonly TimeSpan JOB_TIMEOUT = TimeSpan.FromSeconds(30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_job_queued_on_a_web_server_waits_through_a_restart_and_runs_on_a_worker()
    {
        GreetingInbox onWeb = new();
        GreetingInbox onWorker = new();

        await using HasanaSession web = HasanaServer.Start(postgres, HasanaServer.Greeting(ProcessRole.Web, onWeb));
        await web.StartWorkersAsync();
        Assert.Contains("_framework/blazor.webassembly.js", await web.CreateClient().GetStringAsync("/", Ct));
        Assert.Empty(web.Services.GetServices<BackgroundService>().OfType<JobWorker>());
        await using (AsyncServiceScope scope = web.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IJobQueue>().EnqueueAsync(new Greeting("web"), Ct);

        await web.StopWorkersAsync();
        Assert.False(onWeb.Received.Task.IsCompleted);

        await using HasanaSession worker = web.On(new HasanaServer(postgres.SharedDatabase, builder =>
        {
            HasanaServer.Greeting(ProcessRole.Worker, onWorker)(builder);
            HasanaServer.WorkersStartedByTests(builder);
        }));
        HttpClient client = worker.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/{RemoteRoutes.PREFIX}/About/GetAbout", null, Ct)).StatusCode);
        Assert.Null(worker.Services.GetService<RemoteDispatcher>());
        await worker.StartWorkersAsync();
        Assert.Equal("web", await onWorker.Received.Task.WaitAsync(JOB_TIMEOUT, Ct));
        await worker.StopWorkersAsync();

        await using HasanaDbContext db = worker.OpenDatabase();
        Assert.Empty(await db.Jobs.ToListAsync(Ct));
    }
}
