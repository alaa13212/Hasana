using Hasana.Demo;
using Hasana.Demo.Stores;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Hasana.Server.Apis.Tests;

/// <summary>A demo site's database, filled once from the demo data that comes with it.</summary>
public sealed class DemoInstall(PostgresContainer postgres) : IAsyncLifetime
{
    private const int CONNECTIONS = 10;

    internal const string ACCESS_CODE = "come in";

    internal DemoSettings Settings { get; } = new(
        new NpgsqlConnectionStringBuilder(postgres.SharedDatabase) { Database = "hasana_demo", MaxPoolSize = CONNECTIONS }.ConnectionString,
        Path.Combine(AppContext.BaseDirectory, "sample.json"))
    { AccessCode = ACCESS_CODE, ManageCode = "manage" };

    public async ValueTask InitializeAsync() => await RestartAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <summary>Does what is asked of the site's data, as a restart does.</summary>
    internal Task RestartAsync() => new DemoKeeper(Settings, NullLoggerFactory.Instance).PrepareAsync(CancellationToken.None);

    /// <summary>What <paramref name="read" /> finds in the site's database.</summary>
    internal async Task<T> ReadAsync<T>(Func<HasanaDbContext, Task<T>> read)
    {
        DbContextOptionsBuilder<HasanaDbContext> options = new();
        HasanaDatabase.Configure(options, Settings.ConnectionString);
        await using HasanaDbContext db = new(options.Options);
        return await read(db);
    }
}
