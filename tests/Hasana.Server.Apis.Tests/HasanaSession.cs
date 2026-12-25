using System.Collections.Concurrent;
using System.Net;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Jobs;
using Hasana.Infrastructure.Inbox;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Apis.Tests;

/// <summary>A test's handle to a <see cref="HasanaServer" /> with its own clock, cached API clients and disposal hook.</summary>
internal sealed class HasanaSession : IAsyncDisposable
{
    /// <summary>The longest a call takes to come to the lock it is held up at.</summary>
    private static readonly TimeSpan TURN_TIMEOUT = TimeSpan.FromSeconds(20);

    private readonly HasanaServer _server;
    private readonly Func<ValueTask>? _onDispose;
    private readonly ConcurrentDictionary<(CookieContainer Cookies, DelegatingHandler? Language), IServiceScope> _clients = new();

    public FakeTimeProvider Clock { get; }

    public InMemoryAttachmentStorage Files => _server.Files;

    public FakeSignInProvider Provider => _server.Provider;

    public FakeGitHub GitHub => _server.GitHub;

    public FakeTurnstile Turnstile => _server.Turnstile;

    public FakeSlack Slack => _server.Slack;

    public FakeAsana Asana => _server.Asana;

    public FakePushService Push => _server.Push;

    public RoutedAgentClientDocuments Documents => _server.Documents;

    /// <summary>The address every request to this session's server comes from.</summary>
    public IPAddress VisitorAddress
    {
        get => _server.VisitorAddress;
        set => _server.VisitorAddress = value;
    }

    public string Database => _server.ConnectionString;

    public IServiceProvider Services => _server.Services;

    public AgentClientCalls Agents => new(this);

    public HasanaSession(HasanaServer server, FakeTimeProvider clock, Func<ValueTask>? onDispose = null)
    {
        _server = server;
        Clock = clock;
        _onDispose = onDispose;
    }

    /// <summary>Stops the server's background workers, so the test runs the jobs it needs itself; they start afresh for the next test.</summary>
    public Task StopWorkersAsync() => _server.StopWorkersAsync();

    /// <summary>An Application interface called through the HTTP API with no session cookies.</summary>
    public T Api<T>() where T : notnull => Api<T>(new CookieContainer());

    /// <summary>
    ///     An Application interface called through the HTTP API using <paramref name="cookies" /> and this session's clock,
    ///     from a page in the language <paramref name="language" /> names, or from no page when it is null.
    /// </summary>
    public T Api<T>(CookieContainer cookies, DelegatingHandler? language = null) where T : notnull =>
        _clients.GetOrAdd((cookies, language), BuildClientScope).ServiceProvider.GetRequiredService<T>();

    /// <summary>A browser holding a sealed session cookie for <paramref name="personId" /> at this session's current clock time.</summary>
    public CookieContainer CreateSessionBrowser(long personId) => _server.CreateSessionBrowser(personId, Clock.GetUtcNow());

    /// <summary>An HTTP client that sends this session's clock header on every request.</summary>
    public HttpClient CreateClient() => _server.CreateDefaultClient(new TestClockHandler(Clock));

    /// <summary>A client whose requests pass <paramref name="handlers" /> and send no clock, so the server reads the time as it passes during a request, as for GitHub.</summary>
    public HttpClient CreateOutsideClient(params DelegatingHandler[] handlers) => _server.CreateDefaultClient(handlers);

    /// <summary>An HTTP client wrapped with this session's clock handler and <paramref name="handlers" />.</summary>
    public HttpClient CreateDefaultClient(params DelegatingHandler[] handlers) =>
        _server.CreateDefaultClient([new TestClockHandler(Clock), .. handlers]);

    /// <summary>The live updates a browser holding <paramref name="cookies" /> receives from this server, which runs <paramref name="onSessionEnded" /> when its session has ended.</summary>
    public IChangeFeed ChangeFeed(CookieContainer cookies, Action? onSessionEnded = null) => _server.ChangeFeed(cookies, onSessionEnded);

    /// <summary>The live updates of a browser holding <paramref name="cookies" /> that reach this server through <paramref name="network" />.</summary>
    public IChangeFeed ChangeFeedThrough(CookieContainer cookies, BreakableNetwork network) => _server.ChangeFeedThrough(cookies, network);

    /// <summary>The live updates of a browser holding <paramref name="cookies" /> behind a proxy that lets no transport through.</summary>
    public IChangeFeed ChangeFeedWithoutTransport(CookieContainer cookies) => _server.ChangeFeedWithoutTransport(cookies);

    /// <summary>The live updates of a browser holding <paramref name="cookies" /> whose connection drops once started.</summary>
    public IChangeFeed ChangeFeedDroppingAfterStart(CookieContainer cookies) => _server.ChangeFeedDroppingAfterStart(cookies);

    /// <summary>A connection to this server's live updates hub from a browser holding <paramref name="cookies" />.</summary>
    public HubConnection Connect(CookieContainer cookies) => _server.Connect(cookies);

    /// <summary>Direct access to the database backing this session.</summary>
    public HasanaDbContext OpenDatabase() => TestDatabase.Open(_server.ConnectionString);

    /// <summary>Waits until <paramref name="count" /> calls wait for a lock in this session's database, which must be its own.</summary>
    public Task WaitForBlockedAsync(int count) => WaitUntilBlockedAsync(blocked => blocked >= count);

    /// <summary>Waits until no call waits for a lock in this session's database, which must be its own.</summary>
    public Task WaitForNoneBlockedAsync() => WaitUntilBlockedAsync(blocked => blocked == 0);

    /// <summary>Sends the two calls while <paramref name="stall" /> holds up the first and the first the second; what each was refused for. The database must be this session's own.</summary>
    public async Task<(Refusal? First, Refusal? Second)> InTurnAsync(FormattableString stall, (Func<Task> First, Func<Task> Second) calls)
    {
        await using HasanaDbContext db = OpenDatabase();
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlAsync(stall, TestContext.Current.CancellationToken);
        Task<Refusal?> first = TestWorkspace.OutcomeAsync(calls.First);
        await WaitForBlockedAsync(1).WaitAsync(TURN_TIMEOUT, TestContext.Current.CancellationToken);
        Task<Refusal?> second = TestWorkspace.OutcomeAsync(calls.Second);
        await WaitForBlockedAsync(2).WaitAsync(TURN_TIMEOUT, TestContext.Current.CancellationToken);
        await transaction.CommitAsync(TestContext.Current.CancellationToken);
        return (await first, await second);
    }

    /// <summary>Signs <paramref name="account" /> in through the fake provider using this session's clock.</summary>
    public async Task<SignedInPerson?> SignInThroughProviderAsync(CookieContainer cookies, ProviderAccount account)
    {
        ISignInService signIn = Api<ISignInService>(cookies);
        ProviderSignInFinish answer = Provider.SignIn(await HasanaServer.StartProviderSignInAsync(signIn), account);
        await signIn.FinishProviderSignInAsync(answer, TestContext.Current.CancellationToken);
        return (await signIn.GetStateAsync(TestContext.Current.CancellationToken)).Person;
    }

    /// <summary>Runs one check of the background worker <typeparamref name="TWorker" /> on this server, as it runs each quarter of an hour.</summary>
    public Task RunCheckAsync<TWorker>() where TWorker : PeriodicWorkerBase =>
        ActivatorUtilities.CreateInstance<TWorker>(Services).CheckOnceAsync(TestContext.Current.CancellationToken);

    /// <summary>Sends the notices that are due to Push devices, as the background worker does every second.</summary>
    public Task SendDueNoticesAsync() => ActivatorUtilities.CreateInstance<NoticeDeliveryWorker>(Services).SendDueAsync(TestContext.Current.CancellationToken);

    /// <summary>Runs <c>admin-link</c> against this session's database using this session's clock.</summary>
    public Task<int> RunAdminLinkAsync(TextWriter output, params string[] answers) =>
        _server.RunAdminLinkAsync(new CommandContext(output, Clock), answers);

    public async ValueTask DisposeAsync()
    {
        foreach (IServiceScope scope in _clients.Values)
            scope.Dispose();

        _clients.Clear();
        if (_onDispose is not null)
            await _onDispose();
    }

    private async Task WaitUntilBlockedAsync(Func<int, bool> isEnough)
    {
        await using HasanaDbContext db = OpenDatabase();
        while (!isEnough(await db.Database.SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'").SingleAsync(TestContext.Current.CancellationToken)))
            await Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, TestContext.Current.CancellationToken);
    }

    private IServiceScope BuildClientScope((CookieContainer Cookies, DelegatingHandler? Language) client)
    {
        CookieContainerHandler cookies = new(client.Cookies);
        FailureDetailHandler details = new();
        return TestApiClientFactory.CreateScope(client.Language is null ? CreateDefaultClient(details, cookies) : CreateDefaultClient(details, client.Language, cookies));
    }
}
