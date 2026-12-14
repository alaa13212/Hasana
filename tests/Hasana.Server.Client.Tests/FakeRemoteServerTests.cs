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
        using ServiceProvider provider = BuildProvider(server);
        IAboutService about = provider.GetRequiredService<IAboutService>();

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            about.GetAboutAsync(CancellationToken.None));

        Assert.Contains("AboutService/GetAbout", error.Message);
    }

    [Fact]
    public async Task A_call_records_its_arguments_as_serialized_and_returns_the_configured_answer()
    {
        FakeRemoteServer server = new();
        server.Answer<ITaskService, long>(service => service.QuickAddAsync(default!, default), 42L);
        using ServiceProvider provider = BuildProvider(server);
        ITaskService tasks = provider.GetRequiredService<ITaskService>();

        long id = await tasks.QuickAddAsync(new QuickAddForm { ProjectId = 1, SectionId = 3, Name = "Draft spec" }, CancellationToken.None);

        Assert.Equal(42L, id);
        RecordedCall recorded = Assert.Single(server.CallsTo<ITaskService>(service => service.QuickAddAsync(default!, default)));
        Assert.Equal("Draft spec", recorded.Arguments[0].GetProperty("name").GetString());
        QuickAddForm sent = recorded.Argument<QuickAddForm>();
        Assert.Equal((1L, 3L, "Draft spec"), (sent.ProjectId, sent.SectionId, sent.Name));
    }

    [Fact]
    public async Task A_call_can_be_refused()
    {
        FakeRemoteServer server = new();
        server.Refuse<ITaskService>(service => service.RenameTaskAsync(default!, default), Refusal.UnknownTask);
        using ServiceProvider provider = BuildProvider(server);
        ITaskService tasks = provider.GetRequiredService<ITaskService>();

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
        using ServiceProvider provider = BuildProvider(server);
        IAboutService about = provider.GetRequiredService<IAboutService>();

        Task<AboutInfo> first = about.GetAboutAsync(CancellationToken.None);
        Task<AboutInfo> second = about.GetAboutAsync(CancellationToken.None);

        Assert.False(first.IsCompleted);
        Assert.Equal(new AboutInfo("2.0.0", "New"), await second);

        held.SetResult(new AboutInfo("1.0.0", "Old"));
        Assert.Equal(new AboutInfo("1.0.0", "Old"), await first);
    }

    private static ServiceProvider BuildProvider(FakeRemoteServer server)
    {
        ServiceCollection services = new();
        services.AddSingleton<IRemoteServiceInvoker>(server);
        services.AddApplicationClient();
        return services.BuildServiceProvider();
    }
}
