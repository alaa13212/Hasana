using System.Collections.Concurrent;
using System.Net;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.SignIn;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>A sign-in provider that takes a request and does not answer it.</summary>
public sealed class SlowProviderTests(PostgresContainer postgres, SlowProviderTests.Servers servers) : IClassFixture<SlowProviderTests.Servers>
{
    private static readonly TimeSpan RECHECK = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan SHORT = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan LIMIT = TimeSpan.FromSeconds(30);
    private static readonly ProviderAccount SARA = new("sara-at-provider", "sara@alnoor.example", Name: "Sara Al-Qahtani");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Hasana_waits_10_seconds_for_an_answer()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);

        using HttpClient http = server.Services.GetRequiredService<IHttpClientFactory>().CreateClient(ProviderClient.HTTP_CLIENT_NAME);

        Assert.Equal(TimeSpan.FromSeconds(10), http.Timeout);
    }

    [Theory]
    [InlineData(Step.Configuration)]
    [InlineData(Step.Tokens)]
    public async Task A_re_check_the_provider_does_not_answer_ends_the_session(Step step)
    {
        await using TestWorkspace workspace = await StartAsync(SHORT);
        CookieContainer sara = await SignInAsync(workspace);
        Hang(workspace, step);
        workspace.Server.Clock.Advance(RECHECK);

        Assert.Null((await StateAsync(workspace, sara, Ct)).Person);
    }

    [Theory]
    [InlineData(Step.Configuration, Refusal.ProviderNotAnswering)]
    [InlineData(Step.Tokens, Refusal.ProviderSignInFailed)]
    public async Task A_sign_in_the_provider_does_not_answer_is_refused(Step step, Refusal expected)
    {
        await using TestWorkspace workspace = await StartAsync(SHORT);
        ISignInService signIn = workspace.Server.Api<ISignInService>(new CookieContainer());
        ProviderSignInFinish answer = workspace.Server.Provider.SignIn(await HasanaServer.StartProviderSignInAsync(signIn), SARA);
        Hang(workspace, step);

        await TestWorkspace.AssertRefusedAsync(expected, () => signIn.FinishProviderSignInAsync(answer, Ct));
    }

    [Fact]
    public async Task A_provider_that_does_not_answer_is_not_connected()
    {
        await using TestWorkspace workspace = await StartAsync(SHORT);
        Hang(workspace, Step.Configuration);

        await TestWorkspace.AssertRefusedAsync(Refusal.ProviderUnreachable, () => SignInProviderTests.ConnectAsync(workspace.Server, workspace.Admin.Browser));
    }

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

    [Fact]
    public async Task A_browser_that_leaves_while_it_waits_for_another_re_check_stops_waiting()
    {
        await using TestWorkspace workspace = await StartAsync(Timeout.InfiniteTimeSpan);
        CookieContainer sara = await SignInAsync(workspace);
        CookieContainer saraAgain = new();
        saraAgain.Add(sara.GetAllCookies());
        workspace.Server.Clock.Advance(RECHECK);
        (Task reached, TaskCompletionSource answered) = Hang(workspace, Step.Configuration);
        Task<SignInState> first = StateAsync(workspace, sara, Ct);
        await reached.WaitAsync(LIMIT, Ct);
        using CancellationTokenSource leaving = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        Task<SignInState> second = StateAsync(workspace, saraAgain, leaving.Token);
        await workspace.Server.WaitForBlockedAsync(1);

        await leaving.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second.WaitAsync(LIMIT, Ct));
        await workspace.Server.WaitForNoneBlockedAsync().WaitAsync(LIMIT, Ct);
        answered.SetResult();
        Assert.NotNull((await first).Person);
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
