using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(Hasana.Server.Apis.Tests.PostgresContainer))]

namespace Hasana.Server.Apis.Tests;

/// <summary>One PostgreSQL 16 container for the whole test run; each test takes a fresh database in it.</summary>
public sealed class PostgresContainer : IAsyncLifetime
{
    /// <summary>Enough connections for every test's own pool, which keeps idle connections open while the run goes on.</summary>
    private const int MAX_CONNECTIONS = 1000;

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:16")
        .WithCommand("-c", $"max_connections={MAX_CONNECTIONS}")
        .Build();

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();

    public async Task<string> CreateDatabaseAsync()
    {
        string name = $"hasana_{Guid.NewGuid():N}";
        await using NpgsqlConnection connection = new NpgsqlConnection(_container.GetConnectionString());
        await connection.OpenAsync();
        await using NpgsqlCommand command = new NpgsqlCommand($"CREATE DATABASE {name}", connection);
        await command.ExecuteNonQueryAsync();
        return new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Database = name }.ConnectionString;
    }
}
