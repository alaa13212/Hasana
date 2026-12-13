using Hasana.Application.About;
using Hasana.Application.DependencyInjection;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.RemoteService;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class FakeRemoteServerTests
{
    [Fact]
    public async Task An_unconfigured_call_fails_with_its_name()
    {
        FakeRemoteServer server = new();
        IAboutService about = BuildProxy<IAboutService>(server);

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            about.GetAboutAsync(CancellationToken.None));

        Assert.Contains("AboutService/GetAbout", error.Message);
    }

    [Fact]
    public async Task A_call_records_its_arguments_as_serialized_and_returns_the_configured_answer()
    {
        FakeRemoteServer server = new();
        server.Answer<ITaskService, long>(service => service.QuickAddAsync(default!, default), 42L);
        ITaskService tasks = BuildProxy<ITaskService>(server);

        long id = await tasks.QuickAddAsync(new QuickAddForm { ProjectId = 1, SectionId = 3, Name = "Draft spec" }, CancellationToken.None);

        Assert.Equal(42L, id);
        QuickAddForm sent = Assert.Single(server.Sent<ITaskService, QuickAddForm>(service => service.QuickAddAsync(default!, default)));
        Assert.Equal((1L, 3L, "Draft spec"), (sent.ProjectId, sent.SectionId, sent.Name));
    }

    [Fact]
    public async Task A_call_can_be_refused()
    {
        FakeRemoteServer server = new();
        server.Refuse<ITaskService>(service => service.RenameTaskAsync(default!, default), Refusal.UnknownTask);
        ITaskService tasks = BuildProxy<ITaskService>(server);

        RefusedException error = await Assert.ThrowsAsync<RefusedException>(() =>
            tasks.RenameTaskAsync(new TaskRenameForm { TaskId = 5, Name = "Test" }, CancellationToken.None));

        Assert.Equal(Refusal.UnknownTask, error.Reason);
    }

    [Fact]
    public async Task Holding_the_next_answer_lets_a_later_call_arrive_first()
    {
        FakeRemoteServer server = new();
        server.Answer<IAboutService, AboutInfo>(service => service.GetAboutAsync(default), new AboutInfo("2.0.0", "New"));
        TaskCompletionSource<AboutInfo> held = server.HoldNext<IAboutService, AboutInfo>(service => service.GetAboutAsync(default));
        IAboutService about = BuildProxy<IAboutService>(server);

        Task<AboutInfo> first = about.GetAboutAsync(CancellationToken.None);
        Task<AboutInfo> second = about.GetAboutAsync(CancellationToken.None);

        Assert.False(first.IsCompleted);
        Assert.Equal(new AboutInfo("2.0.0", "New"), await second);

        held.SetResult(new AboutInfo("1.0.0", "Old"));
        Assert.Equal(new AboutInfo("1.0.0", "Old"), await first);
    }

    private static TService BuildProxy<TService>(FakeRemoteServer server) where TService : class
    {
        ServiceCollection services = new();
        services.AddSingleton<IRemoteServiceInvoker>(server);
        services.AddApplicationClient();
        return services.BuildServiceProvider().GetRequiredService<TService>();
    }
}
