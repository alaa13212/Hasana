using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Has the database fail every move of a task in a project until it is disposed.</summary>
internal sealed class FailingMoves : IAsyncDisposable
{
    private readonly ArtTeamCast _cast;

    private FailingMoves(ArtTeamCast cast) => _cast = cast;

    public static async Task<FailingMoves> StartAsync(ArtTeamCast cast)
    {
        await using HasanaDbContext db = cast.Workspace.OpenDatabase();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION fail_move() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'The test fails moves'; END $$;
            CREATE TRIGGER fail_move BEFORE UPDATE ON task_homes FOR EACH ROW EXECUTE FUNCTION fail_move();
            """, TestContext.Current.CancellationToken);
        return new FailingMoves(cast);
    }

    public async ValueTask DisposeAsync()
    {
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_move ON task_homes; DROP FUNCTION fail_move();");
    }
}
