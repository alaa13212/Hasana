using Hasana.Application.Refusals;
using Hasana.Domain.Goals;
using Hasana.Domain.Organisations;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class OrganisationQueryExtensions
{
    /// <summary>The Backlog completion window in days, the default one before the organisation is set up.</summary>
    public static async Task<int> ReadBacklogWindowDaysAsync(this HasanaDbContext db, CancellationToken cancellationToken) =>
        await db.Organisations.Select(organisation => (int?)organisation.BacklogCompletionWindowDays).FirstOrDefaultAsync(cancellationToken)
        ?? Organisation.DEFAULT_BACKLOG_COMPLETION_WINDOW_DAYS;

    /// <summary>The month goal years start, from 1, the default one before the organisation is set up.</summary>
    public static async Task<int> ReadGoalYearStartMonthAsync(this HasanaDbContext db, CancellationToken cancellationToken) =>
        await db.Organisations.Select(organisation => (int?)organisation.GoalYearStartMonth).FirstOrDefaultAsync(cancellationToken)
        ?? GoalYear.DEFAULT_START_MONTH;

    /// <summary>Whether a sign-in provider is connected and password sign-in is off.</summary>
    public static Task<bool> IsPasswordSignInOffAsync(this HasanaDbContext db, CancellationToken cancellationToken) =>
        db.SignInProviders.AnyAsync(provider => provider.IsPasswordSignInOff, cancellationToken);

    /// <summary>Refuses with <see cref="Refusal.PasswordSignInOff" /> while password sign-in is off.</summary>
    public static async Task RequirePasswordSignInOnAsync(this HasanaDbContext db, CancellationToken cancellationToken)
    {
        if (await db.IsPasswordSignInOffAsync(cancellationToken))
            throw new RefusedException(Refusal.PasswordSignInOff);
    }
}
