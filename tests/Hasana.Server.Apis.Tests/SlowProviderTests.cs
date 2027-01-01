using System.Collections.Concurrent;
using System.Net;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.SignIn;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>A sign-in provider that takes a request and does not answer it.</summary>
public sealed class SlowProviderTests(PostgresContainer postgres, SlowProviderTests.Servers servers) : IClassFixture<SlowProviderTests.Servers>
{
    private static readonly TimeSpan RECHECK = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan LIMIT = TimeSpan.FromSeconds(30);
    private static readonly ProviderAccount SARA = new("sara-at-provider", "sara@alnoor.example", Name: "Sara Al-Qahtani");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_browser_that_leaves_while_the_provider_is_opened_frees_the_token_for_its_next_request()
    {
        await using TestWorkspace workspace = await StartAsync(Timeout.InfiniteTimeSpan);
        CookieContainer sara = await SignInAsync(workspace);
        workspace.Server.Clock.Advance(RECHECK);
        (Task left, _) = await LeaveDuringAsync(workspace, (sara, Step.Configuration));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => left.WaitAsync(LIMIT, Ct));

        SignInState state = await StateAsync(workspace, sara, Ct).WaitAsync(LIMIT, Ct);

        Assert.NotNull(state.Person);
        Assert.Equal(1, workspace.Server.Provider.RefreshCount);
    }

    [Fact]
    public async Task A_browser_that_leaves_while_the_token_is_traded_goes_on_with_what_the_provider_gave()
    {
        await using TestWorkspace workspace = await StartAsync(Timeout.InfiniteTimeSpan);
        CookieContainer sara = await SignInAsync(workspace);
        workspace.Server.Clock.Advance(RECHECK);
        (Task left, TaskCompletionSource answered) = await LeaveDuringAsync(workspace, (sara, Step.Tokens));
        Task<SignInState> next = StateAsync(workspace, sara, Ct);
        answered.SetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => left);

        Assert.NotNull((await next.WaitAsync(LIMIT, Ct)).Person);
        Assert.Equal(1, workspace.Server.Provider.RefreshCount);
    }

    /// <summary>A workspace with the provider connected whose requests to it wait <paramref name="timeout" />.</summary>
    private async Task<TestWorkspace> StartAsync(TimeSpan timeout)
    {
        TestWorkspace workspace = await TestWorkspace.StartAloneAsync(postgres, servers.WithTimeout(timeout));
        await SignInProviderTests.ConnectAsync(workspace.Server, workspace.Admin.Browser);
        return workspace;
    }

    private static async Task<CookieContainer> SignInAsync(TestWorkspace workspace)
    {
        CookieContainer browser = new();
        await workspace.Server.SignInThroughProviderAsync(browser, SARA);
        return browser;
    }

    private static Task<SignInState> StateAsync(TestWorkspace workspace, CookieContainer browser, CancellationToken cancellationToken) =>
        workspace.Server.Api<ISignInService>(browser).GetStateAsync(cancellationToken);

    /// <summary>Has the provider leave its next answer at <paramref name="step" /> unsent until the source is completed; the task ends once Hasana waits for it.</summary>
    private static (Task Reached, TaskCompletionSource Answered) Hang(TestWorkspace workspace, Step step)
    {
        FakeSignInProvider provider = workspace.Server.Provider;
        TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (step == Step.Configuration)
            provider.WhileConfigurationIsRead = HangAsync;
        else
            provider.WhileTokensAreSent = HangAsync;
        return (reached.Task, answered);

        Task HangAsync()
        {
            provider.WhileConfigurationIsRead = null;
            provider.WhileTokensAreSent = null;
            reached.SetResult();
            return answered.Task;
        }
    }

    /// <summary>Has the browser of <paramref name="visit" /> ask for its state and leave while the provider hangs at its step; completing the source has the provider answer.</summary>
    private static async Task<(Task Left, TaskCompletionSource Answered)> LeaveDuringAsync(TestWorkspace workspace, (CookieContainer Browser, Step Step) visit)
    {
        (Task reached, TaskCompletionSource answered) = Hang(workspace, visit.Step);
        using CancellationTokenSource leaving = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        Task<SignInState> left = StateAsync(workspace, visit.Browser, leaving.Token);
        await reached.WaitAsync(LIMIT, Ct);
        await leaving.CancelAsync();
        return (left, answered);
    }

    /// <summary>One shared server per provider timeout, disposed once the class ends.</summary>
    public sealed class Servers(PostgresContainer postgres) : IAsyncDisposable
    {
        private readonly ConcurrentDictionary<TimeSpan, Lazy<HasanaServer>> _servers = new();

        public HasanaServer WithTimeout(TimeSpan timeout) => _servers.GetOrAdd(timeout, value => new Lazy<HasanaServer>(() =>
        {
            HasanaServer server = new(postgres.SharedDatabase, builder =>
            {
                HasanaServer.WebOnly(builder);
                HasanaServer.WorkersStartedByTests(builder);
                builder.ConfigureTestServices(services => services.AddHttpClient(ProviderClient.HTTP_CLIENT_NAME).ConfigureHttpClient(http => http.Timeout = value));
            });
            _ = server.Services;
            return server;
        })).Value;

        public async ValueTask DisposeAsync()
        {
            foreach (Lazy<HasanaServer> server in _servers.Values)
            {
                if (server.IsValueCreated)
                    await server.Value.DisposeAsync();
            }
        }
    }

    /// <summary>An answer of the provider that Hasana waits for.</summary>
    public enum Step
    {
        Configuration,
        Tokens,
    }
}
