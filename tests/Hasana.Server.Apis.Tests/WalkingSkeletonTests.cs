using Hasana.Application.About;

namespace Hasana.Server.Apis.Tests;

[Collection<OrganisationTests>]
public sealed class WalkingSkeletonTests(PostgresContainer postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_shell_fetches_the_release_and_schema_through_the_API()
    {
        await using HasanaSession server = await postgres.SharedSessionAsync();

        AboutInfo about = await server.Api<IAboutService>().GetAboutAsync(Ct);

        Assert.Matches(@"^\d+\.\d+\.\d+", about.Version);
        Assert.NotEmpty(about.Schema);
        Assert.Contains("_framework/blazor.webassembly.js", await server.CreateClient().GetStringAsync("/", Ct));
    }

    [Fact]
    public async Task A_server_refuses_to_start_on_a_schema_newer_than_it_knows()
    {
        await using IsolatedDatabase database = await postgres.TakeIsolatedDatabaseAsync();
        await TestDatabase.MigrateAsANewerReleaseWouldAsync(database.ConnectionString, Ct);
        try
        {
            await using HasanaServer older = new(database.ConnectionString, shouldPrepareDatabase: true);
            InvalidOperationException refusal = Assert.Throws<InvalidOperationException>(() => older.CreateClient());
            Assert.Contains("schema is newer than this Hasana release", refusal.Message);
        }
        finally
        {
            await TestDatabase.ForgetTheNewerReleaseAsync(database.ConnectionString, Ct);
        }
    }
}
