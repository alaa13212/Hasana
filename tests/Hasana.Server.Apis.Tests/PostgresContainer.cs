using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using DotNet.Testcontainers.Containers;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.Hosting;
using Npgsql;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

[assembly: AssemblyFixture(typeof(Hasana.Server.Apis.Tests.PostgresContainer))]

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     One PostgreSQL 16 container and one Redis container for the whole test run, with one migrated and set-up
///     database, and the servers that tests share on it. <see cref="OwnRows" /> and <see cref="OwnInstall" /> keep the tests apart.
/// </summary>
public sealed class PostgresContainer : IAsyncLifetime
{
    /// <summary>
    ///     How many statements a connection keeps planned. PostgreSQL plans a statement again on every connection, and
    ///     whenever it was dropped for another, which took it longer than running the statements.
    /// </summary>
    private const int STATEMENTS_KEPT_PLANNED = 1000;

    /// <summary>How many seconds a connection no test uses stays open.</summary>
    private const int IDLE_CONNECTION_SECONDS = 60;

    private const int MAX_CONNECTIONS = 300;

    /// <summary>How many bytes of a running statement PostgreSQL shows <see cref="SlowStatements" />.</summary>
    private const int LONGEST_WATCHED_STATEMENT = 32768;

    /// <summary>The signal that ends PostgreSQL without writing what it holds in memory to disk.</summary>
    private const string STOP_AT_ONCE = "SIGQUIT";

    private const string DATABASE = "hasana_shared";

    /// <summary>Numbers projects, tasks and attachments in the millions, so none of their ids is found by chance in a response.</summary>
    private const string NUMBER_APART =
        """
        ALTER TABLE projects ALTER COLUMN id SET START WITH 7310001 RESTART;
        ALTER TABLE tasks ALTER COLUMN id SET START WITH 8420001 RESTART;
        ALTER TABLE attachments ALTER COLUMN id SET START WITH 9530001 RESTART;
        """;

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:16")
        .WithCreateParameterModifier(TestContainers.RunInit)
        .WithCreateParameterModifier(container => container.StopSignal = STOP_AT_ONCE)
        .WithCommand(
            "-c", $"max_connections={MAX_CONNECTIONS}",
            "-c", "fsync=off",
            "-c", "synchronous_commit=off",
            "-c", "full_page_writes=off",
            "-c", "autovacuum=off",
            "-c", "jit=off",
            "-c", "plan_cache_mode=force_generic_plan",
            "-c", $"track_activity_query_size={LONGEST_WATCHED_STATEMENT}",
            "-c", "wal_level=minimal",
            "-c", "max_wal_senders=0",
            "-c", "shared_buffers=256MB")
        .Build();

    /// <summary>
    ///     The pool every test draws from: two connections for each test that runs at once, as some hold one while another
    ///     waits for it. At most two tests run for each processor, in scripts/test-shard.sh.
    /// </summary>
    private readonly int _poolSize = Math.Max(16, 4 * Environment.ProcessorCount);

    private readonly RedisContainer _redis = new RedisBuilder("redis:7").WithCreateParameterModifier(TestContainers.RunInit).Build();
    private readonly ConcurrentBag<HasanaServer> _ownedServers = new();
    private readonly ConcurrentDictionary<ServerKind, Lazy<HasanaServer>> _servers = new();
    private bool _isReachedDirectly;
    private string _sharedDatabase = string.Empty;
    private HasanaServer _sharedServer = null!;
    private PlannerStatistics? _statistics;
    private Uri _sharedBaseAddress = null!;
    private Cookie[] _adminCookies = [];
    private long _uniqueCounter;

    /// <summary>The connection string of the shared, already-migrated and set-up database.</summary>
    public string SharedDatabase => _sharedDatabase;

    /// <summary>The Redis connection string for multi-container live update tests.</summary>
    public string RedisAddress => _redis.GetConnectionString();

    /// <summary>The workspace admin created once during shared workspace setup.</summary>
    public long AdminId { get; private set; }

    /// <summary>What the PostgreSQL container has been running for long; null until it has started.</summary>
    internal SlowStatementWatch? SlowStatements { get; private set; }

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_container.StartAsync(), _redis.StartAsync());
        _isReachedDirectly = OperatingSystem.IsLinux() && await AnswersAsync(_container.IpAddress);
        SlowStatements = new SlowStatementWatch(_container.GetConnectionString());
        SlowStatements.Start();

        _sharedDatabase = ConnectionTo(DATABASE);
        await ExecuteAsync(_container.GetConnectionString(), $"CREATE DATABASE {DATABASE}");
        await using (HasanaDbContext db = TestDatabase.Open(_sharedDatabase))
            await new DatabaseMigrator(db).MigrateAsync(CancellationToken.None);

        await ExecuteAsync(_sharedDatabase, NUMBER_APART);
        await ExecuteAsync(_sharedDatabase, OwnInstall.Schema);
        NpgsqlConnection.ClearAllPools();

        _sharedServer = ServerOf(ServerKind.WebAndWorkers);

        await SetUpAsync();
        _statistics = new PlannerStatistics(_sharedDatabase);
        _statistics.Start();
        _sharedBaseAddress = _sharedServer.Server.BaseAddress;
    }

    public async ValueTask DisposeAsync()
    {
        await Task.WhenAll(_ownedServers.Select(server => Task.Run(() => server.DisposeAsync().AsTask())));

        if (_statistics is not null)
            await _statistics.DisposeAsync();

        SlowStatements?.Dispose();
        await Task.WhenAll(_container.DisposeAsync().AsTask(), _redis.DisposeAsync().AsTask());
    }

    /// <summary>A monotonically increasing number unique within this test run.</summary>
    public long NextUniqueId() => Interlocked.Increment(ref _uniqueCounter);

    /// <summary>A fresh browser holding a copy of the shared workspace admin's session cookies.</summary>
    public CookieContainer NewAdminBrowser()
    {
        CookieContainer copy = new();
        foreach (Cookie cookie in _adminCookies)
            copy.Add(_sharedBaseAddress, new Cookie(cookie.Name, cookie.Value, cookie.Path));

        return copy;
    }

    /// <summary>A lightweight session on the shared server with its own clock.</summary>
    internal HasanaSession SharedSession() => SharedSession(HasanaServer.START);

    /// <summary>A lightweight session on the shared server whose clock starts at <paramref name="start" />.</summary>
    internal HasanaSession SharedSession(DateTimeOffset start) => new(_sharedServer, start, OwnRows());

    /// <summary>A lightweight session on the shared server that sends email.</summary>
    internal HasanaSession EmailSession() => new(ServerOf(ServerKind.WebWithEmail), HasanaServer.START, OwnRows());

    /// <summary>A session of an install that nobody has set up yet, on the shared server or on one of its own built with <paramref name="configure" />.</summary>
    internal HasanaSession NewInstall(Action<IWebHostBuilder>? configure)
    {
        if (configure is null)
            return NewInstall(ServerKind.WebAndWorkers);

        HasanaServer server = new(_sharedDatabase, builder =>
        {
            configure(builder);
            HasanaServer.WorkersStartedByTests(builder);
        });
        return new HasanaSession(server, HasanaServer.START, new OwnRows { IsSetUp = false }, () => server.DisposeAsync());
    }

    /// <summary>A session of an install that nobody has set up yet, on the shared server of <paramref name="kind" />.</summary>
    internal HasanaSession NewInstall(ServerKind kind) => new(ServerOf(kind), HasanaServer.START, new OwnRows { IsSetUp = false });

    /// <summary>A session on the shared database's server of <paramref name="kind" />, with workers of its own when that kind runs them.</summary>
    internal async Task<HasanaSession> TakeSessionAsync(ServerKind kind)
    {
        HasanaSession session = new(ServerOf(kind == ServerKind.Web ? ServerKind.WebAndWorkers : kind), HasanaServer.START, new OwnRows());
        if (kind is ServerKind.WebAndWorkers or ServerKind.WebAndWorkersWithScanner)
            await session.StartWorkersAsync();

        return session;
    }

    /// <summary>Backs up a new migrated database, restores it into an empty one as docs/backups.md says, and returns what pg_restore complained about.</summary>
    internal async Task<string> RestoreBackupAsync()
    {
        long number = NextUniqueId();
        (string backedUp, string restored) = ($"hasana_backup_{number}", $"hasana_restored_{number}");
        await ExecuteAsync(_container.GetConnectionString(), $"CREATE DATABASE {backedUp}");
        await ExecuteAsync(_container.GetConnectionString(), $"CREATE DATABASE {restored}");
        await using (HasanaDbContext db = TestDatabase.Open(ConnectionTo(backedUp)))
            await new DatabaseMigrator(db).MigrateAsync(CancellationToken.None);

        string user = new NpgsqlConnectionStringBuilder(_container.GetConnectionString()).Username!;
        ExecResult restore = await _container.ExecAsync(["sh", "-c", $"pg_dump -U {user} -d {backedUp} -Fc | pg_restore -U {user} -d {restored} --clean --if-exists --no-owner"]);
        return restore.Stderr;
    }

    /// <summary>The rows at its start of a test that shares the workspace admin with others.</summary>
    private OwnRows OwnRows()
    {
        OwnRows rows = new() { HasSharedAdmin = true };
        rows.Add("people", AdminId);
        return rows;
    }

    private HasanaServer ServerOf(ServerKind kind) => _servers.GetOrAdd(kind, _ => new Lazy<HasanaServer>(() => Started(new HasanaServer(_sharedDatabase, builder =>
    {
        ConfigurationOf(kind)(builder);
        HasanaServer.WorkersStartedByTests(builder);
    })))).Value;

    /// <summary>Sets the install up with the workspace admin whose session every test shares.</summary>
    private async Task SetUpAsync()
    {
        CookieContainer browser = new();
        await _sharedServer.Api<ISetupService>(browser).SetUpAsync(SetupTests.Form(), CancellationToken.None);
        SignInState state = await _sharedServer.Api<ISignInService>(browser).GetStateAsync(CancellationToken.None);
        AdminId = state.Person!.Id;
        _adminCookies = browser.GetAllCookies().ToArray();
    }

    /// <summary><paramref name="server" /> once it has started, as tests that ask it for something at once would each start it.</summary>
    private HasanaServer Started(HasanaServer server)
    {
        _ownedServers.Add(server);
        _ = server.Services;
        return server;
    }

    private string ConnectionTo(string databaseName)
    {
        NpgsqlConnectionStringBuilder builder = new(_container.GetConnectionString())
        {
            Database = databaseName,
            MaxAutoPrepare = STATEMENTS_KEPT_PLANNED,
            AutoPrepareMinUsages = 2,
            NoResetOnClose = true,
            Enlist = false,
            MaxPoolSize = _poolSize,
            ConnectionIdleLifetime = IDLE_CONNECTION_SECONDS,
        };
        if (string.Equals(builder.Host, "localhost", StringComparison.OrdinalIgnoreCase))
            builder.Host = "127.0.0.1";

        if (_isReachedDirectly)
            (builder.Host, builder.Port) = (_container.IpAddress, PostgreSqlBuilder.PostgreSqlPort);

        return builder.ConnectionString;
    }

    private Action<IWebHostBuilder> ConfigurationOf(ServerKind kind) => kind switch
    {
        ServerKind.Web => HasanaServer.WebOnly,
        ServerKind.WebOnHttps => HasanaServer.WebOnHttps,
        ServerKind.WebWithEmail => HasanaServer.WebWithEmail,
        ServerKind.WebAndWorkers => HasanaServer.AllInOne,
        ServerKind.WebAndWorkersWithScanner => HasanaServer.AllInOneWithScanner,
        ServerKind.AgentTools => AgentTestTools.ConfigureWebOnly,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>Whether PostgreSQL can be reached at its container's own address, without Docker's proxy.</summary>
    private static async Task<bool> AnswersAsync(string address)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(1));
        using TcpClient client = new();
        try
        {
            await client.ConnectAsync(address, PostgreSqlBuilder.PostgreSqlPort, timeout.Token);
            return true;
        }
        catch (Exception error) when (error is SocketException or OperationCanceledException)
        {
            return false;
        }
    }

    private static async Task ExecuteAsync(string database, string sql)
    {
        await using NpgsqlConnection connection = new(database);
        await connection.OpenAsync();
        await using NpgsqlCommand command = new(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
