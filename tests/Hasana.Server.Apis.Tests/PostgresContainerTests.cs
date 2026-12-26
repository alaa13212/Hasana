namespace Hasana.Server.Apis.Tests;

public sealed class PostgresContainerTests(PostgresContainer postgres)
{
    private const int CLIENTS_AT_ONCE = 20_000;

    [Fact]
    public async Task A_server_whose_clients_were_made_by_many_tests_at_once_stops_cleanly()
    {
        HasanaServer server = new(postgres.SharedDatabase, HasanaServer.WebOnly);
        server.CreateClient();

        Parallel.For(0, CLIENTS_AT_ONCE, client => _ = client % 2 == 0 ? server.CreateClient() : server.CreateDefaultClient());

        await server.DisposeAsync();
    }
}
