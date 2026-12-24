using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Server.Apis.Tests;

/// <summary>A change that locks what <paramref name="Holding" /> locks first and makes <paramref name="ChangeAsync" /> once another change waits for it.</summary>
internal sealed record RivalChange(FormattableString Holding, Func<HasanaDbContext, Task> ChangeAsync)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Runs <paramref name="call" /> on <paramref name="session" />, whose database must be its own, while this change goes first; fails when the call does not wait.</summary>
    public async Task GoFirstAsync(HasanaSession session, Func<Task> call)
    {
        await using HasanaDbContext db = session.OpenDatabase();
        await using IDbContextTransaction held = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync(Holding, Ct);
        Task calling = call();
        Task waiting = session.WaitForBlockedAsync(1);
        Assert.True(await Task.WhenAny(calling, waiting) == waiting, "The call did not wait for the rival change.");
        await ChangeAsync(db);
        await held.CommitAsync(Ct);
        await calling;
    }
}
