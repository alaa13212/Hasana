using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Has the database fail one kind of write until it is disposed.</summary>
internal sealed class FailingWrites : IAsyncDisposable
{
    private const string FUNCTION = "CREATE FUNCTION fail_write() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'The test fails this write'; END $$;";
    private const string OF_MOVES = FUNCTION + "CREATE TRIGGER fail_write BEFORE UPDATE ON task_homes FOR EACH ROW EXECUTE FUNCTION fail_write();";
    private const string OF_TAGS = FUNCTION + "CREATE TRIGGER fail_write BEFORE INSERT ON task_tags FOR EACH ROW EXECUTE FUNCTION fail_write();";

    private const string OF_MY_TASKS = FUNCTION + "CREATE TRIGGER fail_write BEFORE INSERT OR UPDATE ON my_task_places FOR EACH ROW EXECUTE FUNCTION fail_write();";

    private readonly ArtTeamCast _cast;

    private FailingWrites(ArtTeamCast cast) => _cast = cast;

    /// <summary>Fails every move of a task in a project.</summary>
    public static Task<FailingWrites> OfMovesAsync(ArtTeamCast cast) => StartAsync(cast, OF_MOVES);

    /// <summary>Fails every move of a task on someone's My Tasks.</summary>
    public static Task<FailingWrites> OfMyTasksAsync(ArtTeamCast cast) => StartAsync(cast, OF_MY_TASKS);

    /// <summary>Fails every Tag added to a task.</summary>
    public static Task<FailingWrites> OfTagsAsync(ArtTeamCast cast) => StartAsync(cast, OF_TAGS);

    public async ValueTask DisposeAsync()
    {
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        await db.Database.ExecuteSqlRawAsync("DROP FUNCTION fail_write() CASCADE;");
    }

    private static async Task<FailingWrites> StartAsync(ArtTeamCast cast, string sql)
    {
        await using HasanaDbContext db = cast.Workspace.OpenDatabase();
        await db.Database.ExecuteSqlRawAsync(sql, TestContext.Current.CancellationToken);
        return new FailingWrites(cast);
    }
}
