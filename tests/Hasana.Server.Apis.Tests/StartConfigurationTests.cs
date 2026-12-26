using System.Net;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.SignIn;

namespace Hasana.Server.Apis.Tests;

/// <summary>How often the starts of provider sign-ins, which anyone may ask for, reach the provider.</summary>
[Collection<OrganisationTests>]
public sealed class StartConfigurationTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TimeSpan LIMIT = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MOMENT = TimeSpan.FromSeconds(1);

    private TestWorkspace _workspace = null!;
    private int _readBefore;

    private HasanaSession Server => _workspace.Server;

    /// <summary>How many times the provider's configuration was read since it was connected.</summary>
    private int ReadCount => Server.Provider.ConfigurationCount - _readBefore;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        await ConnectAsync();
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Starts_share_one_read_for_a_minute()
    {
        await StartAsync();
        Server.Clock.Advance(StartConfiguration.KEPT_FOR - MOMENT);
        await StartAsync();
        Assert.Equal(1, ReadCount);

        Server.Clock.Advance(MOMENT);
        await StartAsync();

        Assert.Equal(2, ReadCount);
    }

    [Fact]
    public async Task Starts_at_the_same_time_wait_for_one_read()
    {
        TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Server.Provider.WhileConfigurationIsRead = () => answered.Task;
        Task<string>[] starts = Enumerable.Range(0, 5).Select(_ => StartAsync()).ToArray();
        await Task.Delay(TimeSpan.FromMilliseconds(300), TimeProvider.System, TestContext.Current.CancellationToken);

        answered.SetResult();

        await Task.WhenAll(starts).WaitAsync(LIMIT, TestContext.Current.CancellationToken);
        Assert.Equal(1, ReadCount);
    }

    [Fact]
    public async Task A_failed_read_is_remembered_for_a_few_seconds()
    {
        Server.Provider.IsDown = true;
        await TestWorkspace.AssertRefusedAsync(Refusal.ProviderUnreachable, StartAsync);
        int failed = ReadCount;
        Server.Provider.IsDown = false;
        await TestWorkspace.AssertRefusedAsync(Refusal.ProviderUnreachable, StartAsync);
        Assert.Equal(failed, ReadCount);

        Server.Clock.Advance(StartConfiguration.FAILURE_KEPT_FOR);

        await StartAsync();
    }

    [Fact]
    public async Task Connecting_the_provider_again_has_the_next_start_read_afresh()
    {
        await StartAsync();
        await ConnectAsync();

        await StartAsync();

        Assert.Equal(1, ReadCount);
    }

    [Fact]
    public async Task A_finish_reads_the_configuration_afresh()
    {
        await Server.SignInThroughProviderAsync(new CookieContainer(), new ProviderAccount("sara-at-provider", "sara@alnoor.example"));

        Assert.Equal(2, ReadCount);
    }

    private Task<string> StartAsync() => HasanaServer.StartProviderSignInAsync(Server.Api<ISignInService>());

    private async Task ConnectAsync()
    {
        await SignInProviderTests.ConnectAsync(Server, _workspace.Admin.Browser);
        _readBefore = Server.Provider.ConfigurationCount;
    }
}
