using Npgsql;

namespace Hasana.Demo.Stores;

/// <summary>What has been asked of the demo site's data and not done yet, kept beside its database so a restart finds it.</summary>
internal sealed class DemoRequests(DemoSettings settings)
{
    private const string CREATE_TABLE = "CREATE TABLE IF NOT EXISTS demo_requests (id bigserial PRIMARY KEY, kind text NOT NULL, name text NOT NULL)";

    private readonly DemoDatabases _databases = new(settings);

    public async Task AskAsync(DemoAction action, CancellationToken cancellationToken)
    {
        await using NpgsqlConnection connection = await OpenAsync(cancellationToken);
        await using NpgsqlCommand command = new("INSERT INTO demo_requests (kind, name) VALUES (@kind, @name)", connection);
        command.Parameters.AddWithValue("kind", action.Kind.ToString());
        command.Parameters.AddWithValue("name", action.Name);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>Whether anything is asked for.</summary>
    public async Task<bool> HasAnyAsync(CancellationToken cancellationToken)
    {
        await using NpgsqlConnection connection = await OpenAsync(cancellationToken);
        await using NpgsqlCommand command = new("SELECT EXISTS (SELECT 1 FROM demo_requests)", connection);
        return await command.ExecuteScalarAsync(cancellationToken) is true;
    }

    /// <summary>Takes the oldest request off the list; null when there is none.</summary>
    public async Task<DemoAction?> TakeAsync(CancellationToken cancellationToken)
    {
        await using NpgsqlConnection connection = await OpenAsync(cancellationToken);
        await using NpgsqlCommand command = new("DELETE FROM demo_requests WHERE id = (SELECT min(id) FROM demo_requests) RETURNING kind, name", connection);
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? new DemoAction(Enum.Parse<DemoActionKind>(reader.GetString(0)), reader.GetString(1)) : null;
    }

    private async Task<NpgsqlConnection> OpenAsync(CancellationToken cancellationToken)
    {
        NpgsqlConnection connection = await _databases.OpenMaintenanceAsync(cancellationToken);
        await using NpgsqlCommand command = new(CREATE_TABLE, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return connection;
    }
}
