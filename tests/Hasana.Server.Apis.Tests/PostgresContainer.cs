using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

[assembly: AssemblyFixture(typeof(Hasana.Server.Apis.Tests.PostgresContainer))]

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     One PostgreSQL 16 container and one Redis container for the whole test run, with a single migrated template
///     database, a shared set-up database and server for parallel tests, and pooled isolated servers for singleton tests.
/// </summary>
public sealed class PostgresContainer : IAsyncLifetime
{
    /// <summary>Connections kept free for creating, cloning and resetting databases outside the test pools.</summary>
    internal const int ADMIN_CONNECTIONS = 10;

    /// <summary>The most tests xunit.runner.json lets run at once.</summary>
    private const int MAX_PARALLEL_TESTS = 16;

    /// <summary>The pool every parallel test on the shared database draws from.</summary>
    private const int SHARED_POOL_SIZE = 100;

    /// <summary>The pool of one isolated database, which stays open between tests.</summary>
    private const int ISOLATED_POOL_SIZE = 8;

    /// <summary>How many seconds a connection no test uses stays open.</summary>
    private const int IDLE_CONNECTION_SECONDS = 60;

    private const int MAX_CONNECTIONS = SHARED_POOL_SIZE + MAX_PARALLEL_TESTS * ISOLATED_POOL_SIZE + ADMIN_CONNECTIONS;

    /// <summary>How many bytes of a running statement PostgreSQL shows <see cref="SlowStatements" />.</summary>
    private const int LONGEST_WATCHED_STATEMENT = 32768;

    /// <summary>The signal that ends PostgreSQL without writing what it holds in memory to disk.</summary>
    private const string STOP_AT_ONCE = "SIGQUIT";

    private const string TEMPLATE_DATABASE = "hasana_template";
    private const string SHARED_DATABASE = "hasana_shared";

    private const string FIND_FILLED_TABLES =
        """
        SELECT format('%I', relname) FROM pg_class
        WHERE relnamespace = 'public'::regnamespace AND relkind = 'r' AND relname NOT IN ('__EFMigrationsHistory', @kept) AND pg_relation_size(oid) > 0
        """;

    private const string RESTART_SEQUENCES =
        """
        SELECT setval(format('%I.%I', schemaname, sequencename)::regclass, start_value, false) FROM pg_sequences
        WHERE last_value IS NOT NULL AND sequencename <> @kept || '_id_seq'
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

    private readonly RedisContainer _redis = new RedisBuilder("redis:7").WithCreateParameterModifier(TestContainers.RunInit).Build();
    private readonly SemaphoreSlim _templateLock = new(1, 1);
    private readonly ConcurrentStack<IsolatedSlot> _isolatedSlots = new();
    private readonly ConcurrentBag<HasanaServer> _ownedServers = new();
    private readonly Outbox _sharedOutbox = new();
    private readonly FakeClamAv _scanner = new();
    private readonly Lazy<HasanaServer> _emailServer;
    private readonly Lazy<HasanaServer> _agentToolsServer;
    private bool _isReachedDirectly;
    private string _sharedDatabase = string.Empty;
    private HasanaServer _sharedServer = null!;
    private PlannerStatistics? _statistics;
    private Uri _sharedBaseAddress = null!;
    private Cookie[] _adminCookies = [];
    private long _uniqueCounter;
    private long _databaseCounter;

    /// <summary>The connection string of the shared, already-migrated and set-up database.</summary>
    public string SharedDatabase => _sharedDatabase;

    /// <summary>The Redis connection string for multi-container live update tests.</summary>
    public string RedisAddress => _redis.GetConnectionString();

    /// <summary>The workspace admin created once during shared workspace setup.</summary>
    public long AdminId { get; private set; }

    /// <summary>What the PostgreSQL container has been running for long; null until it has started.</summary>
    internal SlowStatementWatch? SlowStatements { get; private set; }

    public PostgresContainer()
    {
        _emailServer = new Lazy<HasanaServer>(() => Track(new HasanaServer(_sharedDatabase, HasanaServer.Email(_sharedOutbox))));
        _agentToolsServer = new Lazy<HasanaServer>(() => Track(new HasanaServer(_sharedDatabase, AgentTestTools.ConfigureWebOnly)));
    }

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_container.StartAsync(), _redis.StartAsync());
        _isReachedDirectly = OperatingSystem.IsLinux() && await AnswersAsync(_container.IpAddress);
        SlowStatements = new SlowStatementWatch(_container.GetConnectionString());
        SlowStatements.Start();

        string templateConnection = ConnectionFor(TEMPLATE_DATABASE, ISOLATED_POOL_SIZE);
        await ExecuteAsync(_container.GetConnectionString(), $"CREATE DATABASE {TEMPLATE_DATABASE}");
        await using (HasanaDbContext db = TestDatabase.Open(templateConnection))
            await new DatabaseMigrator(db).MigrateAsync(CancellationToken.None);

        NpgsqlConnection.ClearAllPools();
        await TerminateConnectionsAsync(TEMPLATE_DATABASE);

        _sharedDatabase = await CloneFromTemplateAsync(SHARED_DATABASE, SHARED_POOL_SIZE);
        _sharedServer = Track(new HasanaServer(_sharedDatabase, HasanaServer.WebOnly));

        CookieContainer adminBrowser = new();
        await _sharedServer.Api<ISetupService>(adminBrowser).SetUpAsync(SetupTests.Form(), CancellationToken.None);
        SignInState state = await _sharedServer.Api<ISignInService>(adminBrowser).GetStateAsync(CancellationToken.None);
        AdminId = state.Person!.Id;
        _statistics = new PlannerStatistics(_sharedDatabase);
        _statistics.Start();
        _sharedBaseAddress = _sharedServer.Server.BaseAddress;
        _adminCookies = adminBrowser.GetAllCookies().ToArray();
    }

    public async ValueTask DisposeAsync()
    {
        await Task.WhenAll(_ownedServers.Select(server => Task.Run(() => server.DisposeAsync().AsTask())));

        if (_statistics is not null)
            await _statistics.DisposeAsync();

        SlowStatements?.Dispose();
        _scanner.Dispose();
        _templateLock.Dispose();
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
    internal HasanaSession SharedSession(DateTimeOffset start) => new(_sharedServer, new FakeTimeProvider(start));

    /// <summary>A lightweight session on the shared server with SMTP email captured in the returned outbox.</summary>
    internal (HasanaSession Session, Outbox Outbox) EmailSession() =>
        (new HasanaSession(_emailServer.Value, new FakeTimeProvider(HasanaServer.START)), _sharedOutbox);

    /// <summary>A lightweight session on the shared server with the extra MCP test tools registered.</summary>
    internal HasanaSession AgentToolsSession() => new(_agentToolsServer.Value, new FakeTimeProvider(HasanaServer.START));

    /// <summary>
    ///     Checks out a pooled isolated server of <paramref name="kind" /> with an empty migrated database, reset for one
    ///     test, whose background workers start afresh and stop again when the test returns it.
    /// </summary>
    internal async Task<HasanaSession> TakeIsolatedSessionAsync(IsolatedServer kind = IsolatedServer.Web)
    {
        IsolatedSlot slot = await TakeSlotAsync();
        if (slot.Servers.TryGetValue(kind, out HasanaServer? server))
        {
            server.ResetForReuse();
        }
        else
        {
            server = Track(new HasanaServer(slot.Database, builder =>
            {
                ConfigurationOf(kind)(builder);
                HasanaServer.WorkersStartedByTests(builder);
            }));
            slot.Servers.Add(kind, server);
        }

        await server.StartWorkersAsync();

        return new HasanaSession(server, server.Clock, async () =>
        {
            await server.StopWorkersAsync();
            _isolatedSlots.Push(slot);
        });
    }

    /// <summary>Checks out a pooled isolated migrated database for a test that builds its own custom server.</summary>
    internal async Task<IsolatedDatabase> TakeIsolatedDatabaseAsync()
    {
        IsolatedSlot slot = await TakeSlotAsync();
        return new IsolatedDatabase(slot.Database, () => _isolatedSlots.Push(slot));
    }

    /// <summary>The isolated database returned last, emptied, or a new one when tests hold them all. The keys its servers hold in memory stay.</summary>
    private async Task<IsolatedSlot> TakeSlotAsync()
    {
        if (!_isolatedSlots.TryPop(out IsolatedSlot? slot))
            return new IsolatedSlot(await CloneFromTemplateAsync($"hasana_iso_{Interlocked.Increment(ref _databaseCounter)}", ISOLATED_POOL_SIZE));

        await EmptyAsync(slot.Database, "data_protection_keys");
        return slot;
    }

    private HasanaServer Track(HasanaServer server)
    {
        _ownedServers.Add(server);
        return server;
    }

    private string ConnectionFor(string databaseName, int poolSize)
    {
        NpgsqlConnectionStringBuilder builder = new(_container.GetConnectionString())
        {
            Database = databaseName,
            MaxAutoPrepare = 100,
            AutoPrepareMinUsages = 2,
            NoResetOnClose = true,
            Enlist = false,
            MaxPoolSize = poolSize,
            ConnectionIdleLifetime = IDLE_CONNECTION_SECONDS,
        };
        if (string.Equals(builder.Host, "localhost", StringComparison.OrdinalIgnoreCase))
            builder.Host = "127.0.0.1";

        if (_isReachedDirectly)
            (builder.Host, builder.Port) = (_container.IpAddress, PostgreSqlBuilder.PostgreSqlPort);

        return builder.ConnectionString;
    }

    private async Task<string> CloneFromTemplateAsync(string databaseName, int poolSize)
    {
        await _templateLock.WaitAsync();
        try
        {
            await ExecuteAsync(_container.GetConnectionString(), $"CREATE DATABASE {databaseName} TEMPLATE {TEMPLATE_DATABASE}");
            return ConnectionFor(databaseName, poolSize);
        }
        finally
        {
            _templateLock.Release();
        }
    }

    private Action<IWebHostBuilder> ConfigurationOf(IsolatedServer kind) => kind switch
    {
        IsolatedServer.Web => HasanaServer.WebOnly,
        IsolatedServer.WebOnHttps => HasanaServer.WebOnHttps,
        IsolatedServer.WebAndWorkers => HasanaServer.AllInOne,
        IsolatedServer.WebAndWorkersWithScanner => builder => HasanaServer.AllInOne(builder.UseSetting(FakeClamAv.SETTING, _scanner.Address)),
        IsolatedServer.AgentTools => AgentTestTools.ConfigureWebOnly,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    private Task TerminateConnectionsAsync(string databaseName) => ExecuteAsync(
        _container.GetConnectionString(),
        $"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{databaseName}' AND pid <> pg_backend_pid()");

    /// <summary>
    ///     Empties the few tables a test filled, but for <paramref name="keptTable" />, which is many times quicker than truncating all.
    ///     The replica role turns foreign keys off, so any order works. The vacuum gives the pages back, so the next test's rows lie in order.
    /// </summary>
    private static async Task EmptyAsync(string database, string keptTable)
    {
        await using NpgsqlConnection connection = new(database);
        await connection.OpenAsync();
        List<string> filled = new();
        await using (NpgsqlCommand find = new(FIND_FILLED_TABLES, connection))
        {
            find.Parameters.AddWithValue("kept", keptTable);
            await using NpgsqlDataReader reader = await find.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                filled.Add(reader.GetString(0));
        }

        if (filled.Count > 0)
        {
            string deletes = string.Concat(filled.Select(table => $"DELETE FROM {table};"));
            await using NpgsqlCommand delete = new($"BEGIN; SET LOCAL session_replication_role = replica; {deletes} COMMIT", connection);
            await delete.ExecuteNonQueryAsync();
            await using NpgsqlCommand vacuum = new($"VACUUM {string.Join(", ", filled)}", connection);
            await vacuum.ExecuteNonQueryAsync();
        }

        await using NpgsqlCommand restart = new(RESTART_SEQUENCES, connection);
        restart.Parameters.AddWithValue("kept", keptTable);
        await restart.ExecuteNonQueryAsync();
    }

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

    /// <summary>An isolated database and the servers that tests have started on it.</summary>
    private sealed record IsolatedSlot(string Database)
    {
        public Dictionary<IsolatedServer, HasanaServer> Servers { get; } = new();
    }
}
