using Hasana.Application.About;

namespace Hasana.Server.Apis.Tests;

public sealed class WalkingSkeletonTests(PostgresContainer postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_shell_fetches_the_release_and_schema_through_the_API()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);

        AboutInfo about = await server.Api<IAboutService>().GetAboutAsync(Ct);

        Assert.Matches(@"^\d+\.\d+\.\d+", about.Version);
        Assert.NotEmpty(about.Schema);
        Assert.Contains("_framework/blazor.webassembly.js", await server.CreateClient().GetStringAsync("/", Ct));
    }

    [Fact]
    public async Task A_server_refuses_to_start_on_a_schema_newer_than_it_knows()
    {
        string database = await postgres.TakeDatabaseAsync();
        await using (HasanaServer current = new(database))
            current.CreateClient();

        await TestDatabase.MigrateAsANewerReleaseWouldAsync(database, Ct);

        await using HasanaServer older = new(database);
        InvalidOperationException refusal = Assert.Throws<InvalidOperationException>(() => older.CreateClient());
        Assert.Contains("schema is newer than this Hasana release", refusal.Message);

        await TestDatabase.ForgetTheNewerReleaseAsync(database, Ct);
    }
}
