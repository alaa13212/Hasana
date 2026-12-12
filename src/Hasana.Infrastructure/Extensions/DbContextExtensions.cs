using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class DbContextExtensions
{
    /// <summary>How many times a change is made again before a conflict is given up on.</summary>
    private const int MAX_ATTEMPTS = 50;

    /// <summary>
    ///     Runs <paramref name="change" />, which reads what it changes and saves it, again on fresh data while another save of a row
    ///     it changes wins the race.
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
            catch (DbUpdateConcurrencyException) when (attempt < MAX_ATTEMPTS)
            {
                db.ChangeTracker.Clear();
            }
        }
    }
}
