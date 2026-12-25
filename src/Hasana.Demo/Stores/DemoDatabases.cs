using Npgsql;

namespace Hasana.Demo.Stores;

/// <summary>The databases on the demo site's server: its own, its backups and the one a reset fills.</summary>
internal sealed class DemoDatabases(DemoSettings settings)
{
    private const string MAINTENANCE_DATABASE = "postgres";

    /// <summary>The names of the databases that start with <paramref name="prefix" />, in order.</summary>
    public async Task<IReadOnlyList<string>> ListAsync(string prefix, CancellationToken cancellationToken)
    {
        await using NpgsqlConnection connection = await OpenAsync(MAINTENANCE_DATABASE, cancellationToken);
        await using NpgsqlCommand command = new("SELECT datname FROM pg_database WHERE starts_with(datname, @prefix) ORDER BY datname", connection);
        command.Parameters.AddWithValue("prefix", prefix);
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        List<string> names = new();
        while (await reader.ReadAsync(cancellationToken))
            names.Add(reader.GetString(0));

        return names;
    }

    /// <summary>Whether <paramref name="database" /> exists and holds an organisation.</summary>
    public async Task<bool> IsFilledAsync(string database, CancellationToken cancellationToken)
    {
        if (!(await ListAsync(database, cancellationToken)).Contains(database))
            return false;

        await using NpgsqlConnection connection = await OpenAsync(database, cancellationToken);
        await using NpgsqlCommand tables = new("SELECT to_regclass('public.organisations') IS NOT NULL", connection);
        if (await tables.ExecuteScalarAsync(cancellationToken) is not true)
            return false;

        await using NpgsqlCommand rows = new("SELECT EXISTS (SELECT 1 FROM organisations)", connection);
        return await rows.ExecuteScalarAsync(cancellationToken) is true;
    }

    /// <summary>Makes <paramref name="to" /> a copy of <paramref name="from" />, in place of any database of that name.</summary>
    public async Task CopyAsync(string from, string to, CancellationToken cancellationToken)
    {
        await DropAsync(to, cancellationToken);
        await DisconnectAsync(from, cancellationToken);
        await RunAsync($"CREATE DATABASE {Quoted(to)} TEMPLATE {Quoted(from)}", cancellationToken);
    }

    /// <summary>Makes <paramref name="database" /> an empty database, in place of any of that name.</summary>
    public async Task CreateAsync(string database, CancellationToken cancellationToken)
    {
        await DropAsync(database, cancellationToken);
        await RunAsync($"CREATE DATABASE {Quoted(database)}", cancellationToken);
    }

    /// <summary>Puts <paramref name="from" /> in the place of <paramref name="to" />, which it replaces.</summary>
    public async Task MoveAsync(string from, string to, CancellationToken cancellationToken)
    {
        await DisconnectAsync(from, cancellationToken);
        await DropAsync(to, cancellationToken);
        await RunAsync($"ALTER DATABASE {Quoted(from)} RENAME TO {Quoted(to)}", cancellationToken);
    }

    public Task DropAsync(string database, CancellationToken cancellationToken)
    {
        NpgsqlConnection.ClearAllPools();
        return RunAsync($"DROP DATABASE IF EXISTS {Quoted(database)} WITH (FORCE)", cancellationToken);
    }

    /// <summary>Opens a connection to the server's own database.</summary>
    public Task<NpgsqlConnection> OpenMaintenanceAsync(CancellationToken cancellationToken) => OpenAsync(MAINTENANCE_DATABASE, cancellationToken);

    private static string Quoted(string name) => $"\"{name.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

    private async Task DisconnectAsync(string database, CancellationToken cancellationToken)
    {
        NpgsqlConnection.ClearAllPools();
        await using NpgsqlConnection connection = await OpenAsync(MAINTENANCE_DATABASE, cancellationToken);
        await using NpgsqlCommand command = new("SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = @database AND pid <> pg_backend_pid()", connection);
        command.Parameters.AddWithValue("database", database);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task RunAsync(string statement, CancellationToken cancellationToken)
    {
        await using NpgsqlConnection connection = await OpenAsync(MAINTENANCE_DATABASE, cancellationToken);
        await using NpgsqlCommand command = new(statement, connection);
        command.CommandTimeout = 0;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<NpgsqlConnection> OpenAsync(string database, CancellationToken cancellationToken)
    {
        NpgsqlConnection connection = new(settings.ConnectionTo(database));
        await connection.OpenAsync(cancellationToken);
        return connection;
    }
}
