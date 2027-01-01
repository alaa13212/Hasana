using System.Collections.Concurrent;
using System.Net;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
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
    ///     How many statements a connection keeps planned. PostgreSQL plans a statement again on every connection, whenever
    ///     it was dropped for another, and after an ANALYZE of its tables, which took it longer than running the statements.
    /// </summary>
    private const int STATEMENTS_KEPT_PLANNED = 400;

    /// <summary>How many bytes each connection of PostgreSQL may keep without using them, which were hundreds of megabytes for all.</summary>
    private const string UNUSED_MEMORY_KEPT = "4194304";

    /// <summary>The bytes from which a block of PostgreSQL's memory is given back as soon as it is not used.</summary>
    private const string BLOCK_GIVEN_BACK = "1048576";

    /// <summary>How many seconds a connection no test uses stays open.</summary>
    private const int IDLE_CONNECTION_SECONDS = 3600;

    /// <summary>
    ///     The connections for whoever opens one without a lane of <see cref="DatabaseLanes" />, as the migrations do.
    /// </summary>
    private const int POOL_SIZE = 24;

    private const int MAX_CONNECTIONS = 300;

    /// <summary>How many bytes of a running statement PostgreSQL shows <see cref="SlowStatements" />.</summary>
    private const int LONGEST_WATCHED_STATEMENT = 32768;

    /// <summary>The signal that ends PostgreSQL without writing what it holds in memory to disk.</summary>
    private const string STOP_AT_ONCE = "SIGQUIT";

    /// <summary>Where PostgreSQL makes its sockets in its container.</summary>
    private const string SOCKETS_INSIDE = "/var/run/postgresql";

    private const string DATABASE = "hasana_shared";

    /// <summary>Numbers projects, tasks and attachments in the millions, so none of their ids is found by chance in a response.</summary>
    private const string NUMBER_APART =
        """
        ALTER TABLE projects ALTER COLUMN id SET START WITH 7310001 RESTART;
        ALTER TABLE tasks ALTER COLUMN id SET START WITH 8420001 RESTART;
        ALTER TABLE attachments ALTER COLUMN id SET START WITH 9530001 RESTART;
        """;

    /// <summary>How often PostgreSQL is asked whether it takes connections yet; each second by default.</summary>
    private static readonly TimeSpan READY_INTERVAL = TimeSpan.FromMilliseconds(50);

    /// <summary>The directory PostgreSQL answers in, beside its port, where its container shares the kernel with the tests; null elsewhere.</summary>
    private static readonly string? SOCKETS = OperatingSystem.IsLinux() ? Directory.CreateTempSubdirectory("hasana-postgres-").CreateSubdirectory("sockets").FullName : null;

    private readonly PostgreSqlContainer _container = WithSockets(new PostgreSqlBuilder("postgres:16"))
        .WithCreateParameterModifier(TestContainers.RunInit)
        .WithCreateParameterModifier(container => container.StopSignal = STOP_AT_ONCE)
        .WithEnvironment("POSTGRES_INITDB_ARGS", "--no-sync")
        .WithEnvironment("MALLOC_TRIM_THRESHOLD_", UNUSED_MEMORY_KEPT)
        .WithEnvironment("MALLOC_MMAP_THRESHOLD_", BLOCK_GIVEN_BACK)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted(["pg_isready", "-h", "localhost"], wait => wait.WithInterval(READY_INTERVAL)))
        .WithCommand(
            "-c", $"max_connections={MAX_CONNECTIONS}",
            "-c", "fsync=off",
            "-c", "synchronous_commit=off",
            "-c", "full_page_writes=off",
            "-c", "autovacuum=off",
            "-c", "jit=off",
            "-c", "enable_seqscan=off",
            "-c", "plan_cache_mode=force_generic_plan",
            "-c", "join_collapse_limit=1",
            "-c", "from_collapse_limit=1",
            "-c", $"track_activity_query_size={LONGEST_WATCHED_STATEMENT}",
            "-c", "wal_level=minimal",
            "-c", "max_wal_senders=0",
            "-c", "shared_buffers=256MB")
        .Build();

    private readonly RedisContainer _redis = new RedisBuilder("redis:7").WithCreateParameterModifier(TestContainers.RunInit).Build();
    private readonly ConcurrentBag<HasanaServer> _ownedServers = new();
    private readonly ConcurrentDictionary<ServerKind, Lazy<HasanaServer>> _servers = new();
    private Task _startingRedis = Task.CompletedTask;
    private string _sharedDatabase = string.Empty;
    private HasanaServer _sharedServer = null!;
    private Uri _sharedBaseAddress = null!;
    private Cookie[] _adminCookies = [];
    private long _uniqueCounter;

    /// <summary>The connection string of the shared, already-migrated and set-up database.</summary>
    public string SharedDatabase => _sharedDatabase;

    /// <summary>The workspace admin created once during shared workspace setup.</summary>
    public long AdminId { get; private set; }

    /// <summary>What the PostgreSQL container has been running for long; null until it has started.</summary>
    internal SlowStatementWatch? SlowStatements { get; private set; }

    public async ValueTask InitializeAsync()
    {
        Task compiling = Task.Run(CompileMigrations);
        _startingRedis = _redis.StartAsync();
        await _container.StartAsync();
        if (SOCKETS is not null)
            await _container.ExecAsync(["chmod", "0777", SOCKETS_INSIDE]);

        SlowStatements = new SlowStatementWatch(_container.GetConnectionString());
        SlowStatements.Start();

        _sharedDatabase = ConnectionTo(DATABASE);
        await ExecuteAsync(_container.GetConnectionString(), $"CREATE DATABASE {DATABASE}");
        Task<HasanaServer> starting = Task.Run(() => ServerOf(ServerKind.WebAndWorkers));
        await compiling;
        await using (HasanaDbContext db = TestDatabase.Open(_sharedDatabase))
            await new DatabaseMigrator(db).MigrateAsync(CancellationToken.None);

        await ExecuteAsync(_sharedDatabase, NUMBER_APART);
        await ExecuteAsync(_sharedDatabase, OwnInstall.Schema);
        _sharedServer = await starting;
        NpgsqlConnection.ClearAllPools();

        await SetUpAsync();
        _sharedBaseAddress = _sharedServer.Server.BaseAddress;
    }

    public async ValueTask DisposeAsync()
    {
        await Task.WhenAll(_ownedServers.Select(server => Task.Run(() => server.DisposeAsync().AsTask())));

        SlowStatements?.Dispose();
        await Task.WhenAll(_container.DisposeAsync().AsTask(), _redis.DisposeAsync().AsTask());
        if (SOCKETS is not null)
            Directory.Delete(Path.GetDirectoryName(SOCKETS)!, true);
    }

    /// <summary>The Redis connection string for multi-container live update tests, once Redis has started, for which no other test waits.</summary>
    public async Task<string> RedisAddressAsync()
    {
        await _startingRedis;
        return _redis.GetConnectionString();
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
            AutoPrepareMinUsages = 1,
            NoResetOnClose = true,
            Enlist = false,
            MaxPoolSize = POOL_SIZE,
            ConnectionIdleLifetime = IDLE_CONNECTION_SECONDS,
        };
        if (string.Equals(builder.Host, "localhost", StringComparison.OrdinalIgnoreCase))
            builder.Host = "127.0.0.1";

        if (SOCKETS is not null)
            (builder.Host, builder.Port) = (SOCKETS, PostgreSqlBuilder.PostgreSqlPort);

        return builder.ConnectionString;
    }

    private static PostgreSqlBuilder WithSockets(PostgreSqlBuilder postgres) => SOCKETS is null ? postgres : postgres.WithBindMount(SOCKETS, SOCKETS_INSIDE);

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

    /// <summary>
    ///     Has the migrations compiled, on every processor while the containers start: each holds the whole model of its time, and compiling them one by one took most of the time to migrate.
    /// </summary>
    private static void CompileMigrations()
    {
        using HasanaDbContext db = TestDatabase.Open(string.Empty);
        IMigrationsAssembly migrations = db.GetService<IMigrationsAssembly>();
        Parallel.ForEach(migrations.Migrations.Values, type =>
        {
            Migration migration = migrations.CreateMigration(type, db.Database.ProviderName!);
            _ = migration.TargetModel;
            _ = migration.UpOperations;
        });
        _ = db.GetService<IMigrator>().GenerateScript();
    }

    private static async Task ExecuteAsync(string database, string sql)
    {
        await using NpgsqlConnection connection = new(database);
        await connection.OpenAsync();
        await using NpgsqlCommand command = new(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
