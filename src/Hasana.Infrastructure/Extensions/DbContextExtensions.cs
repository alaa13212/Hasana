using Microsoft.EntityFrameworkCore;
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

    /// <summary>Whether a save failed because a row with the same unique values exists.</summary>
    public static bool IsDuplicate(this DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    /// <summary>Whether another save changed a row first, added the one this save adds, or removed or newly referred to a row this save refers to or removes.</summary>
    private static bool IsLostRace(DbUpdateException exception) =>
        exception is DbUpdateConcurrencyException || exception.IsDuplicate()
                                                  || exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation };
}
