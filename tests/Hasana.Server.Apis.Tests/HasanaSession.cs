using System.Collections.Concurrent;
using System.Data.Common;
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
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace Hasana.Server.Apis.Tests;

/// <summary>A test's handle to a <see cref="HasanaServer" /> with its own clock, cached API clients and disposal hook.</summary>
internal sealed class HasanaSession : IAsyncDisposable
{
    /// <summary>The longest a call takes to come to the lock it is held up at.</summary>
    private static readonly TimeSpan TURN_TIMEOUT = TimeSpan.FromSeconds(20);

    /// <summary>The tables of what waits to be done, where a test finds only its own.</summary>
    private static readonly string[] QUEUES = ["jobs", "notice_deliveries", "date_changes", "assignment_changes", "status_changes"];

    private readonly HasanaServer _server;
    private readonly Func<ValueTask>? _onDispose;
    private readonly ConcurrentDictionary<(CookieContainer Cookies, DelegatingHandler? Language), IServiceScope> _clients = new();

    private readonly CallingTest? _test;
    private readonly DbContextOptions<HasanaDbContext>? _database;
    private readonly ConcurrentDictionary<int, bool> _connections = new();
    private readonly List<BackgroundService> _workers = new();

    private OutsideWorld World => _test?.World ?? _server.Own;

    public FakeTimeProvider Clock { get; }

    public InMemoryAttachmentStorage Files => World.Files;

    public FakeSignInProvider Provider => World.Provider;

    public FakeGitHub GitHub => World.GitHub;

    public FakeTurnstile Turnstile => World.Turnstile;

    public FakeSlack Slack => World.Slack;

    public FakeAsana Asana => World.Asana;

    public FakePushService Push => World.Push;

    public RoutedAgentClientDocuments Documents => _server.Documents;

    /// <summary>The address every request of this session comes from.</summary>
    public IPAddress VisitorAddress
    {
        get => World.VisitorAddress;
        set => World.VisitorAddress = value;
    }

    public string Database => _server.ConnectionString;

    /// <summary>The services of the server, which work for this test when the caller uses them.</summary>
    public IServiceProvider Services
    {
        get
        {
            _test?.Enter();
            return _server.Services;
        }
    }

    public AgentClientCalls Agents => new(this);

    public HasanaSession(HasanaServer server, FakeTimeProvider clock, Func<ValueTask>? onDispose = null)
    {
        _server = server;
        Clock = clock;
        _onDispose = onDispose;
    }

    /// <summary>A session of one test on a server that all tests share, whose clock starts at <paramref name="start" />. The server and the test read only <paramref name="alone" /> in it, or every row when it is null.</summary>
    public HasanaSession(HasanaServer server, DateTimeOffset start, Func<ValueTask>? onDispose = null, OwnRows? alone = null)
    {
        _server = server;
        _onDispose = onDispose;
        Clock = new FakeTimeProvider(start);
        _test = new CallingTest(new OutsideWorld(Clock), alone) { IsAlone = alone is not null };
        DbContextOptionsBuilder<HasanaDbContext> options = new();
        HasanaDatabase.Configure(options, server.ConnectionString).AddInterceptors(new OwnRows.Noting(_test), new OwnRows.Narrowing(_test, alone is null ? QUEUES : []), new Connections(_connections));
        _database = options.Options;
    }

    /// <summary>Another session of the same test, on <paramref name="server" />.</summary>
    public HasanaSession On(HasanaServer server) => new(server, HasanaServer.START, () => server.DisposeAsync(), _test is { IsAlone: true } ? _test.Rows : null);

    /// <summary>Starts every background worker for this test alone.</summary>
    public async Task StartWorkersAsync()
    {
        foreach (Type type in _server.WorkerTypes)
        {
            BackgroundService worker = (BackgroundService)ActivatorUtilities.CreateInstance(Services, type);
            _workers.Add(worker);
            await AloneAsync(() => worker.StartAsync(CancellationToken.None), type == typeof(JobWorker) || type == typeof(NoticeDeliveryWorker) ? ["jobs", "notice_deliveries"] : []);
        }
    }

    /// <summary>Stops the server's background workers, so the test runs the jobs it needs itself; they start afresh for the next test.</summary>
    public async Task StopWorkersAsync()
    {
        if (_test is null)
            await _server.StopWorkersAsync();

        await Task.WhenAll(_workers.Select(worker => worker.StopAsync(CancellationToken.None)));
        _workers.Clear();
    }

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
    public HttpClient CreateClient() => CreateDefaultClient();

    /// <summary>A client whose requests pass <paramref name="handlers" /> and send no clock, so the server reads the time as it passes during a request, as for GitHub.</summary>
    public HttpClient CreateOutsideClient(params DelegatingHandler[] handlers) => _server.CreateDefaultClient([.. ForTest(), .. handlers]);

    /// <summary>An HTTP client wrapped with this session's clock handler and <paramref name="handlers" />.</summary>
    public HttpClient CreateDefaultClient(params DelegatingHandler[] handlers) =>
        _server.CreateDefaultClient([new TestClockHandler(Clock), .. ForTest(), .. handlers]);

    /// <summary>The live updates a browser holding <paramref name="cookies" /> receives from this server, which runs <paramref name="onSessionEnded" /> when its session has ended.</summary>
    public IChangeFeed ChangeFeed(CookieContainer cookies, Action? onSessionEnded = null) => _server.ChangeFeed(cookies, onSessionEnded, _test);

    /// <summary>The live updates of a browser holding <paramref name="cookies" /> that reach this server through <paramref name="network" />.</summary>
    public IChangeFeed ChangeFeedThrough(CookieContainer cookies, BreakableNetwork network) => _server.ChangeFeedThrough(cookies, network, _test);

    /// <summary>The live updates of a browser holding <paramref name="cookies" /> behind a proxy that lets no transport through.</summary>
    public IChangeFeed ChangeFeedWithoutTransport(CookieContainer cookies) => _server.ChangeFeedWithoutTransport(cookies, _test);

    /// <summary>The live updates of a browser holding <paramref name="cookies" /> whose connection drops once started.</summary>
    public IChangeFeed ChangeFeedDroppingAfterStart(CookieContainer cookies) => _server.ChangeFeedDroppingAfterStart(cookies, _test);

    /// <summary>A connection to this server's live updates hub from a browser holding <paramref name="cookies" />.</summary>
    public HubConnection Connect(CookieContainer cookies) => _server.Connect(cookies, _test);

    /// <summary>Direct access to the database backing this session.</summary>
    public HasanaDbContext OpenDatabase() => _database is null ? TestDatabase.Open(_server.ConnectionString) : new HasanaDbContext(_database);

    /// <summary>Waits until <paramref name="count" /> calls wait for a lock that a connection of <see cref="OpenDatabase" /> holds.</summary>
    public Task WaitForBlockedAsync(int count) => WaitUntilBlockedAsync(blocked => blocked >= count);

    /// <summary>Waits until no call waits for a lock that a connection of <see cref="OpenDatabase" /> holds.</summary>
    public Task WaitForNoneBlockedAsync() => WaitUntilBlockedAsync(blocked => blocked == 0);

    /// <summary>Sends the two calls while <paramref name="stall" /> holds up the first and the first the second; what each was refused for.</summary>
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
        AloneAsync(() => ActivatorUtilities.CreateInstance<TWorker>(Services).CheckOnceAsync(TestContext.Current.CancellationToken));

    /// <summary>Sends the notices that are due to Push devices, as the background worker does every second.</summary>
    public Task SendDueNoticesAsync() => AloneAsync(() => ActivatorUtilities.CreateInstance<NoticeDeliveryWorker>(Services).SendDueAsync(TestContext.Current.CancellationToken), "notice_deliveries");

    /// <summary>Runs <c>admin-link</c> against this session's database using this session's clock.</summary>
    public Task<int> RunAdminLinkAsync(TextWriter output, params string[] answers) =>
        _server.RunAdminLinkAsync(new CommandContext(output, Clock), answers);

    /// <summary>Runs <paramref name="work" /> for this test, reading only its own rows in <paramref name="tables" />, or in every table when there are none.</summary>
    public Task AloneAsync(Func<Task> work, params string[] tables) => _test is null ? work() : _test.RunAsync(() =>
    {
        OwnRows.ReadAlone(tables);
        return work();
    });

    public async ValueTask DisposeAsync()
    {
        foreach (IServiceScope scope in _clients.Values)
            scope.Dispose();

        _clients.Clear();
        if (_test is not null)
            await StopWorkersAsync();

        _test?.Dispose();
        if (_onDispose is not null)
            await _onDispose();
    }

    private async Task WaitUntilBlockedAsync(Func<int, bool> isEnough)
    {
        await using HasanaDbContext db = OpenDatabase();
        while (!isEnough(await (_database is null ? AllBlocked(db) : BlockedBy(db, [.. _connections.Keys])).SingleAsync(TestContext.Current.CancellationToken)))
            await Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, TestContext.Current.CancellationToken);
    }

    private static IQueryable<int> AllBlocked(HasanaDbContext db) =>
        db.Database.SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'");

    /// <summary>How many calls wait for a lock of <paramref name="holders" />, or for a call that does.</summary>
    private static IQueryable<int> BlockedBy(HasanaDbContext db, int[] holders) => db.Database.SqlQuery<int>(
        $"""
         WITH RECURSIVE held(pid) AS (
             SELECT unnest({holders})
             UNION
             SELECT waiting.pid FROM pg_stat_activity waiting JOIN held ON held.pid = ANY(pg_blocking_pids(waiting.pid)) WHERE waiting.wait_event_type = 'Lock'
         )
         SELECT count(*)::int AS "Value" FROM held WHERE pid <> ALL({holders})
         """);

    private DelegatingHandler[] ForTest() => _test is null ? [] : [new CallingTest.Handler(_test)];

    private IServiceScope BuildClientScope((CookieContainer Cookies, DelegatingHandler? Language) client)
    {
        CookieContainerHandler cookies = new(client.Cookies);
        FailureDetailHandler details = new();
        return TestApiClientFactory.CreateScope(client.Language is null ? CreateDefaultClient(details, cookies) : CreateDefaultClient(details, client.Language, cookies));
    }

    /// <summary>Keeps the processes that serve the open connections in <paramref name="open" />.</summary>
    private sealed class Connections(ConcurrentDictionary<int, bool> open) : DbConnectionInterceptor
    {
        public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) => open[((NpgsqlConnection)connection).ProcessID] = true;

        public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            open[((NpgsqlConnection)connection).ProcessID] = true;
            return Task.CompletedTask;
        }

        public override ValueTask<InterceptionResult> ConnectionClosingAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
        {
            open.TryRemove(((NpgsqlConnection)connection).ProcessID, out _);
            return ValueTask.FromResult(result);
        }

        public override InterceptionResult ConnectionClosing(DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
        {
            open.TryRemove(((NpgsqlConnection)connection).ProcessID, out _);
            return result;
        }
    }
}
