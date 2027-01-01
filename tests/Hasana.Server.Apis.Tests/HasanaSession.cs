using System.Collections.Concurrent;
using System.Net;
using Hasana.Application.Jobs;
using Hasana.Application.PasswordResets;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Jobs;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.PasswordResets;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Apis.Tests;

/// <summary>A test's handle to a <see cref="HasanaServer" /> with its own clock, cached API clients and disposal hook.</summary>
internal sealed class HasanaSession : IAsyncDisposable
{
    /// <summary>The longest a call takes to come to the lock it is held up at.</summary>
    private static readonly TimeSpan TURN_TIMEOUT = TimeSpan.FromSeconds(20);

    /// <summary>The longest <see cref="LetQueueAsync" /> waits.</summary>
    private static readonly TimeSpan QUEUE_PATIENCE = TimeSpan.FromSeconds(1);

    private readonly HasanaServer _server;
    private readonly Func<ValueTask>? _onDispose;
    private readonly ConcurrentDictionary<(CookieContainer Cookies, DelegatingHandler? Language), IServiceScope> _clients = new();

    private readonly CallingTest _test;
    private readonly DbContextOptions<HasanaDbContext> _database;
    private readonly List<BackgroundService> _workers = new();

    private OutsideWorld World => _test.World;

    public FakeTimeProvider Clock { get; }

    public InMemoryAttachmentStorage Files => World.Files;

    public FakeSignInProvider Provider => World.Provider;

    public FakePictureHost ProviderPictures => World.ProviderPictures;

    public FakeGitHub GitHub => World.GitHub;

    public FakeTurnstile Turnstile => World.Turnstile;

    public FakeSlack Slack => World.Slack;

    public FakeAsana Asana => World.Asana;

    public FakePushService Push => World.Push;

    public Outbox Outbox => World.Outbox;

    public RecordingNoticeChannel Notices => World.Notices;

    public RecordingChangePublisher Changes => World.Changes;

    public ServerLog Log => World.Log;

    public FakeClamAv Scanner => World.Scanner;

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
            _test.Enter();
            return _server.Services;
        }
    }

    public AgentClientCalls Agents => new(this);

    /// <summary>A session of one test on a server that all tests share, whose clock starts at <paramref name="start" />. <paramref name="rows" /> are those the test has added already.</summary>
    public HasanaSession(HasanaServer server, DateTimeOffset start, OwnRows rows, Func<ValueTask>? onDispose = null)
    {
        _server = server;
        _onDispose = onDispose;
        Clock = new FakeTimeProvider(start);
        _test = new CallingTest(new OutsideWorld(Clock), rows);
        DbContextOptionsBuilder<HasanaDbContext> options = new();
        CompiledQueries.Share(HasanaDatabase.Configure(options, server.ConnectionString)).AddInterceptors(new OwnRows.Noting(_test), new OwnRows.Narrowing(_test), new OwnInstall(_test), new RepeatedReads.Answering(_test), new Connections(_test));
        _database = options.Options;
    }

    /// <summary>Shows <paramref name="interceptors" /> each statement the server sends for this test from now on.</summary>
    public void Intercept(params DbCommandInterceptor[] interceptors)
    {
        foreach (DbCommandInterceptor interceptor in interceptors)
            _test.Interceptors.Enqueue(interceptor);
    }

    /// <summary>Runs <paramref name="work" /> with <paramref name="setting" /> in force for this test.</summary>
    public async Task WithSettingAsync((string Key, string Value) setting, Func<Task> work)
    {
        _test.Settings[setting.Key] = setting.Value;
        try
        {
            await work();
        }
        finally
        {
            _test.Settings.TryRemove(setting.Key, out _);
        }
    }

    /// <summary>Has this test read the rows of others too from now on, so that PostgreSQL finds them as it does in an install.</summary>
    public void ReadAll() => _test.Rows.IsReadingAll = true;

    /// <summary>Counts the rows that <paramref name="added" /> finds among the test's own, as SQL of the test itself added them: the table of each and its id.</summary>
    public async Task OwnAsync(FormattableString added, CancellationToken cancellationToken)
    {
        _test.Rows.IsReadingAll = true;
        await using (HasanaDbContext db = OpenDatabase())
        {
            foreach (AddedRow row in await db.Database.SqlQuery<AddedRow>(added).ToListAsync(cancellationToken))
                _test.Rows.Add(row.Table, row.Id);
        }

        _test.Rows.IsReadingAll = false;
    }

    /// <summary>Another session of the same test, on <paramref name="server" />.</summary>
    public HasanaSession On(HasanaServer server) => new(server, HasanaServer.START, _test.Rows, () => server.DisposeAsync());

    /// <summary>Starts every continuous background worker for this test alone; periodic workers are run with <see cref="RunCheckAsync{TWorker}" />.</summary>
    public async Task StartWorkersAsync()
    {
        foreach (Type type in _server.WorkerTypes)
        {
            if (type.IsSubclassOf(typeof(PeriodicWorkerBase)))
                continue;

            BackgroundService worker = (BackgroundService)ActivatorUtilities.CreateInstance(Services, type);
            _workers.Add(worker);
            await RunAsync(() => worker.StartAsync(CancellationToken.None));
        }
    }

    /// <summary>Stops the server's background workers, so the test runs the jobs it needs itself; they start afresh for the next test.</summary>
    public async Task StopWorkersAsync()
    {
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

    /// <summary>A browser holding a sealed session cookie for <paramref name="personId" /> stamped at <paramref name="issuedAt" />.</summary>
    public CookieContainer CreateSessionBrowser(long personId, DateTimeOffset issuedAt) => _server.CreateSessionBrowser(personId, issuedAt);

    /// <summary>Names this test on <paramref name="request" />, which no client of this session sends.</summary>
    public void Mark(HttpRequest request) => request.Headers[CallingTest.HEADER] = _test.Key;

    /// <summary>An HTTP client that sends this session's clock header on every request.</summary>
    public HttpClient CreateClient() => CreateDefaultClient();

    /// <summary>A client whose requests pass <paramref name="handlers" /> and send no clock, so the server reads the time as it passes during a request, as for GitHub.</summary>
    public HttpClient CreateOutsideClient(params DelegatingHandler[] handlers) => _server.CreateDefaultClient([.. ForTest(), .. handlers]);

    /// <summary>An HTTP client wrapped with this session's clock handler and <paramref name="handlers" />.</summary>
    public HttpClient CreateDefaultClient(params DelegatingHandler[] handlers) =>
        _server.CreateDefaultClient([new TestClockHandler(Clock), .. ForTest(), .. handlers]);

    /// <summary>The live updates a browser holding <paramref name="cookies" /> receives from this server, which runs <paramref name="onSessionEnded" /> when its session has ended.</summary>
    public IChangeFeed ChangeFeed(CookieContainer cookies, Action? onSessionEnded = null) => _server.ChangeFeed(new Listener(cookies, _test) { OnSessionEnded = onSessionEnded ?? (() => { }) });

    /// <summary>The live updates of a browser holding <paramref name="cookies" /> that reach this server through <paramref name="network" />.</summary>
    public IChangeFeed ChangeFeedThrough(CookieContainer cookies, BreakableNetwork network) => _server.ChangeFeedThrough(new Listener(cookies, _test), network);

    /// <summary>The live updates of a browser holding <paramref name="cookies" /> behind a proxy that lets no transport through.</summary>
    public IChangeFeed ChangeFeedWithoutTransport(CookieContainer cookies) => _server.ChangeFeedWithoutTransport(new Listener(cookies, _test));

    /// <summary>The live updates of a browser holding <paramref name="cookies" /> whose connection drops once started.</summary>
    public IChangeFeed ChangeFeedDroppingAfterStart(CookieContainer cookies) => _server.ChangeFeedDroppingAfterStart(new Listener(cookies, _test));

    /// <summary>A connection to this server's live updates hub from a browser holding <paramref name="cookies" />.</summary>
    public HubConnection Connect(CookieContainer cookies) => _server.Connect(new Listener(cookies, _test));

    /// <summary>Direct access to the database backing this session.</summary>
    public HasanaDbContext OpenDatabase() => new(_database);

    /// <summary>Waits until <paramref name="count" /> calls of this test wait for a lock.</summary>
    public Task WaitForBlockedAsync(int count) => WaitUntilBlockedAsync(blocked => blocked >= count, TestContext.Current.CancellationToken);

    /// <summary>Waits until <paramref name="count" /> calls of this test wait for the open transaction of <paramref name="holder" /> to end, themselves or through others that wait for it.</summary>
    public async Task WaitForBlockedByAsync(HasanaDbContext holder, int count = 1)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        int holderId = await holder.Database.SqlQuery<int>($"SELECT pg_backend_pid() AS \"Value\"").SingleAsync(cancellationToken);
        await using HasanaDbContext db = OpenDatabase();
        await PollUntilAsync(async () => await CountAsync() >= count, cancellationToken);

        Task<int> CountAsync()
        {
            int[] connections = [.. _test.Connections.Keys];
            return db.Database.SqlQuery<int>(
                $"""
                 WITH RECURSIVE waits AS MATERIALIZED (
                     SELECT pid, unnest(pg_blocking_pids(pid)) AS blocker FROM pg_stat_activity WHERE wait_event_type = 'Lock'
                 ), held_up (pid) AS (
                     SELECT pid FROM waits WHERE blocker = {holderId}
                     UNION
                     SELECT waits.pid FROM waits INNER JOIN held_up ON waits.blocker = held_up.pid
                 )
                 SELECT count(*)::int AS "Value" FROM held_up WHERE pid = ANY({connections})
                 """).SingleAsync(cancellationToken);
        }
    }

    /// <summary>Waits until <paramref name="count" /> calls of this test wait for a lock, for a second at most, as some may end or wait for another before they reach one.</summary>
    public async Task LetQueueAsync(int count)
    {
        using CancellationTokenSource patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        patience.CancelAfter(QUEUE_PATIENCE);
        try
        {
            await WaitUntilBlockedAsync(blocked => blocked >= count, patience.Token);
        }
        catch (OperationCanceledException) when (!TestContext.Current.CancellationToken.IsCancellationRequested)
        {
        }
    }

    /// <summary>Waits until no call of this test waits for a lock.</summary>
    public Task WaitForNoneBlockedAsync() => WaitUntilBlockedAsync(blocked => blocked == 0, TestContext.Current.CancellationToken);

    /// <summary>How many transactions the calls of this test hold open without a statement running.</summary>
    public async Task<int> CountIdleTransactionsAsync()
    {
        int[] connections = [.. _test.Connections.Keys];
        await using HasanaDbContext db = OpenDatabase();
        return await db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE pid = ANY({connections}) AND state LIKE 'idle in transaction%'")
            .SingleAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Sends the two calls while <paramref name="stall" /> holds up the first and the first the second; what each was refused for.</summary>
    public async Task<(Refusal? First, Refusal? Second)> InTurnAsync(FormattableString stall, (Func<Task> First, Func<Task> Second) calls)
    {
        await using HasanaDbContext db = OpenDatabase();
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlAsync(stall, TestContext.Current.CancellationToken);
        Task<Refusal?> first = TestWorkspace.OutcomeAsync(calls.First);
        await WaitForBlockedByAsync(db).WaitAsync(TURN_TIMEOUT, TestContext.Current.CancellationToken);
        Task<Refusal?> second = TestWorkspace.OutcomeAsync(calls.Second);
        await WaitForBlockedByAsync(db, 2).WaitAsync(TURN_TIMEOUT, TestContext.Current.CancellationToken);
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
    public Task RunCheckAsync<TWorker>() where TWorker : PeriodicWorkerBase => RunCheckUntilAsync<TWorker>(TestContext.Current.CancellationToken);

    /// <summary>As <see cref="RunCheckAsync{TWorker}" />, on a server that shuts down when <paramref name="stoppingToken" /> says so.</summary>
    public Task RunCheckUntilAsync<TWorker>(CancellationToken stoppingToken) where TWorker : PeriodicWorkerBase =>
        RunAsync(() => ActivatorUtilities.CreateInstance<TWorker>(Services).CheckOnceAsync(stoppingToken));

    /// <summary>Sends the notices that are due to Push devices, as the background worker does every second.</summary>
    public Task SendDueNoticesAsync() => RunAsync(() => ActivatorUtilities.CreateInstance<NoticeDeliveryWorker>(Services).SendDueAsync(TestContext.Current.CancellationToken));

    /// <summary>Asks for a password reset link for <paramref name="email" /> and runs the job that emails it.</summary>
    public async Task RequestPasswordResetAsync(string email)
    {
        await Api<IPasswordResetService>().RequestAsync(new PasswordResetRequest { Email = email }, TestContext.Current.CancellationToken);
        await SendPasswordResetsAsync();
    }

    /// <summary>Runs the queued jobs that email password reset links.</summary>
    public async Task SendPasswordResetsAsync()
    {
        using DueJobs due = new(this, JobRunner<SendPasswordReset>.Type);
        while (await due.TryRunNextAsync())
        {
        }
    }

    /// <summary>Runs <c>admin-link</c> with <paramref name="answers" /> as the image would, for this test's install and with this session's clock.</summary>
    public async Task<int> RunAdminLinkAsync(TextWriter output, params string[] answers)
    {
        string database = await _test.Rows.ShowInstallAsync(Database, TestContext.Current.CancellationToken);
        return await AdminLinkCommand.RunAsync([.. answers, $"--ConnectionStrings:Hasana={database}"], new CommandContext(output, Clock));
    }

    /// <summary>Runs <paramref name="work" /> for this test.</summary>
    public Task RunAsync(Func<Task> work) => _test.RunAsync(work);

    public async ValueTask DisposeAsync()
    {
        foreach (IServiceScope scope in _clients.Values)
            scope.Dispose();

        _clients.Clear();
        World.End();
        await StopWorkersAsync();
        _test.Dispose();
        if (_onDispose is not null)
            await _onDispose();
    }

    private async Task WaitUntilBlockedAsync(Func<int, bool> isEnough, CancellationToken cancellationToken)
    {
        await using HasanaDbContext db = OpenDatabase();
        await PollUntilAsync(async () => isEnough(await BlockedAmong(db, [.. _test.Connections.Keys]).SingleAsync(cancellationToken)), cancellationToken);
    }

    private static async Task PollUntilAsync(Func<Task<bool>> isReached, CancellationToken cancellationToken)
    {
        while (!await isReached())
            await Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, cancellationToken);
    }

    /// <summary>How many of <paramref name="connections" />, those of one test, wait for a lock, but for a wait for a table that no connection of the test keeps up, itself or through others.</summary>
    private static IQueryable<int> BlockedAmong(HasanaDbContext db, int[] connections) =>
        db.Database.SqlQuery<int>(
            $"""
             WITH RECURSIVE waits (pid, is_for_table, blocker) AS (
                 SELECT pid, wait_event = 'relation', unnest(pg_blocking_pids(pid)) FROM pg_stat_activity WHERE pid = ANY({connections}) AND wait_event_type = 'Lock'
                 UNION
                 SELECT pid, is_for_table, unnest(pg_blocking_pids(blocker)) FROM waits WHERE blocker <> ALL({connections})
             )
             SELECT count(DISTINCT pid)::int AS "Value" FROM waits WHERE NOT is_for_table OR blocker = ANY({connections})
             """);

    private DelegatingHandler[] ForTest() => [new CallingTest.Handler(_test)];

    private IServiceScope BuildClientScope((CookieContainer Cookies, DelegatingHandler? Language) client)
    {
        CookieContainerHandler cookies = new(client.Cookies);
        FailureDetailHandler details = new();
        return TestApiClientFactory.CreateScope(client.Language is null ? CreateDefaultClient(details, cookies) : CreateDefaultClient(details, client.Language, cookies));
    }

    private sealed record AddedRow(string Table, long Id);
}
