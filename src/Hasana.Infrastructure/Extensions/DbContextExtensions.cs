using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Hasana.Infrastructure.Extensions;

internal static class DbContextExtensions
{
    /// <summary>How many times a change is made again before a conflict is given up on.</summary>
    private const int MAX_ATTEMPTS = 50;

    /// <summary>
    ///     Runs <paramref name="change" />, which reads what it changes and saves it, again on fresh data while another save of the
    ///     same rows wins the race.
    /// </summary>
    public static async Task ChangeResolvingConflictsAsync(this DbContext db, Func<Task> change)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                await change();
                return;
            }
            catch (DbUpdateException exception) when (attempt < MAX_ATTEMPTS && IsLostRace(exception))
            {
                db.ChangeTracker.Clear();
            }
        }
    }

    /// <summary>
    ///     Runs <paramref name="change" /> in one transaction that holds the rows of the tasks in <paramref name="taskIds" />; it
    ///     reads what it changes and saves it, and is run again as in
    ///     <see cref="ChangeResolvingConflictsAsync" />.
    /// </summary>
    public static Task ChangeHoldingTasksAsync(this DbContext db, long[] taskIds, Func<Task> change) =>
        db.ChangeHoldingAsync($"SELECT 1 FROM tasks WHERE id = ANY({taskIds}) ORDER BY id FOR NO KEY UPDATE", change);

    /// <summary>As <see cref="ChangeHoldingTasksAsync" />, holding the row of the project with <paramref name="projectId" />.</summary>
    public static Task ChangeHoldingProjectAsync(this DbContext db, long projectId, Func<Task> change) =>
        db.ChangeHoldingAsync($"SELECT 1 FROM projects WHERE id = {projectId} FOR NO KEY UPDATE", change);

    /// <summary>Whether a save failed because a row with the same unique values exists.</summary>
    public static bool IsDuplicate(this DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    private static Task ChangeHoldingAsync(this DbContext db, FormattableString hold, Func<Task> change) =>
        db.ChangeResolvingConflictsAsync(async () =>
        {
            await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlAsync(hold);
            await change();
            await transaction.CommitAsync();
        });

    /// <summary>Whether another save changed a row first, added the one this save adds, removed or newly referred to a row this save refers to or removes, or locked rows this save waits for while waiting for its own.</summary>
    private static bool IsLostRace(DbUpdateException exception) =>
        exception is DbUpdateConcurrencyException || exception.IsDuplicate()
                                                  || exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.DeadlockDetected };
}
