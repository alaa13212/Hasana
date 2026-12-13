namespace Hasana.Server.Apis.Tests;

/// <summary>A leased isolated test database that returns to the pool on disposal.</summary>
internal sealed class IsolatedDatabase(string connectionString, Action<string> release) : IAsyncDisposable
{
    public string ConnectionString { get; } = connectionString;

    public ValueTask DisposeAsync()
    {
        release(ConnectionString);
        return ValueTask.CompletedTask;
    }
}
