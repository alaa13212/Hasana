using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class StatusChangeExtensions
{
    /// <summary>When the last offer to undo one of <paramref name="statusChanges" /> still open at <paramref name="now" /> ends; null when none is open.</summary>
    public static Task<DateTimeOffset?> FindLastExpiryAsync(this IQueryable<StatusChange> statusChanges, DateTimeOffset now, CancellationToken cancellationToken) =>
        statusChanges.Where(change => change.ExpiresAt > now).MaxAsync(change => (DateTimeOffset?)change.ExpiresAt, cancellationToken);
}
