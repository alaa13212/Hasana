using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.SignIn;

/// <summary>Re-checks a session against its person's account state and, for a provider sign-in, against the provider.</summary>
internal sealed class SessionRechecks(
    HasanaDbContext db,
    IProviderConnections connections,
    IProviderClient client,
    ILogger<SessionRechecks> logger) : ISessionRechecks
{
    public async Task<SessionRecheck> RecheckAsync(SessionToRecheck session, CancellationToken cancellationToken)
    {
        if (!await db.People.AnyAsync(person => person.Id == session.PersonId && person.DeactivatedAt == null, cancellationToken))
            return SessionRecheck.ENDED;

        if (session.ProviderRefreshToken is not { } refreshToken)
            return SessionRecheck.Continues(null);

        try
        {
            OpenedProvider opened = await connections.OpenAsync(cancellationToken);
            return SessionRecheck.Continues(await client.RefreshAsync(opened, refreshToken, cancellationToken));
        }
        catch (RefusedException refused)
        {
            logger.LogWarning("Session re-check failed at the sign-in provider for PersonId={PersonId} Reason={Reason}", session.PersonId, refused.Reason);
            return SessionRecheck.ENDED;
        }
    }
}
