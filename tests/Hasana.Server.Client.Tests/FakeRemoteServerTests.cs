using Hasana.Application.DependencyInjection;
using Hasana.Application.Tasks;
using Hasana.RemoteService;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class FakeRemoteServerTests
{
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

    private static ServiceProvider BuildProvider(FakeRemoteServer server)
    {
        ServiceCollection services = new();
        services.AddSingleton<IRemoteServiceInvoker>(server);
        services.AddApplicationClient();
        return services.BuildServiceProvider();
    }
}
