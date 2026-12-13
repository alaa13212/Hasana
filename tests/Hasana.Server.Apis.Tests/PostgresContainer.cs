using System.Collections.Concurrent;
using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(Hasana.Server.Apis.Tests.PostgresContainer))]

namespace Hasana.Server.Apis.Tests;

/// <summary>One PostgreSQL 16 container for the whole test run; the tests of a class take turns on the class's database in it.</summary>
public sealed class PostgresContainer : IAsyncLifetime
{
    /// <summary>Enough connections for every class's own pool, which keeps idle connections open while the run goes on.</summary>
    private const int MAX_CONNECTIONS = 1000;

    /// <summary>Empties every table but the migration history, and does nothing to a database not migrated yet.</summary>
    private const string CLEAR =
        """
        DO $$
        DECLARE tables text;
        BEGIN
            SELECT string_agg(format('%I', tablename), ', ') INTO tables
            FROM pg_tables WHERE schemaname = 'public' AND tablename <> '__EFMigrationsHistory';
            IF tables IS NOT NULL THEN
                EXECUTE 'TRUNCATE ' || tables || ' RESTART IDENTITY CASCADE';
            END IF;
        END $$
        """;

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:16")
        .WithCommand("-c", $"max_connections={MAX_CONNECTIONS}")
        .Build();

    private readonly ConcurrentDictionary<string, ClassDatabases> _classes = new();

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();

    /// <summary>
    ///     The running test class's database, emptied of what its earlier tests left. A test that asks again gets another
    ///     database. The first server to start on a database migrates it.
    /// </summary>
    public async Task<string> TakeDatabaseAsync()
    {
        ITestContext context = TestContext.Current;
        ClassDatabases databases = _classes.GetOrAdd(context.TestClass!.UniqueID, _ => new ClassDatabases());
        if (databases.Next(context.Test!.UniqueID) is not { } database)
            return databases.Add(await CreateDatabaseAsync());

        await ExecuteAsync(database, CLEAR);
        return database;
    }

    private async Task<string> CreateDatabaseAsync()
    {
        string name = $"hasana_{Guid.NewGuid():N}";
        await ExecuteAsync(_container.GetConnectionString(), $"CREATE DATABASE {name}");
        return new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Database = name }.ConnectionString;
    }

    private static async Task ExecuteAsync(string database, string sql)
    {
        await using NpgsqlConnection connection = new(database);
        await connection.OpenAsync();
        await using NpgsqlCommand command = new(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>The databases of one test class, whose tests run one after another.</summary>
    private sealed class ClassDatabases
    {
        private readonly List<string> _databases = new();
        private string? _test;
        private int _taken;

        /// <summary>The next database <paramref name="test" /> has not taken yet, or null when a new one is needed.</summary>
        public string? Next(string test)
        {
            if (_test != test)
                (_test, _taken) = (test, 0);

            return _taken < _databases.Count ? _databases[_taken++] : null;
        }

        public string Add(string database)
        {
            _databases.Add(database);
            _taken++;
            return database;
        }
    }
}
