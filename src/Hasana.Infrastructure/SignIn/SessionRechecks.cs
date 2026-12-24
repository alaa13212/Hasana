using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Extensions;
using Hasana.Domain.SignIn;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Secrets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.SignIn;

/// <summary>Re-checks a session against its person's account state and the sign-in it came from.</summary>
internal sealed class SessionRechecks(
    HasanaDbContext db,
    IProviderConnections connections,
    IProviderClient client,
    IOrganisationSecrets secrets,
    TimeProvider clock,
    ILogger<SessionRechecks> logger) : ISessionRechecks
{
    public async Task<SessionRecheck> RecheckAsync(SessionToRecheck session, CancellationToken cancellationToken)
    {
        if (!await db.People.AnyAsync(person => person.Id == session.PersonId && person.DeactivatedAt == null, cancellationToken))
            return SessionRecheck.ENDED;

        if (session.SignIn.Method == SignInMethod.Password && await db.IsPasswordSignInOffAsync(cancellationToken))
            return SessionRecheck.ENDED;

        if (session.SignIn.ProviderRefreshToken is not { } refreshToken)
            return SessionRecheck.Continues(null);

        try
        {
            return SessionRecheck.Continues(await TradeAsync(refreshToken, cancellationToken));
        }
        catch (RefusedException refused)
        {
            logger.LogWarning("Session re-check failed at the sign-in provider for PersonId={PersonId} Reason={Reason}", session.PersonId, refused.Reason);
            return SessionRecheck.ENDED;
        }
    }

    /// <summary>
    ///     Trades <paramref name="refreshToken" /> at the provider one request at a time and answers the token to hold from now on;
    ///     a request holding a token traded less than <see cref="ProviderTokenTrade.REUSE_WINDOW" /> ago gets the token given for it.
    ///     Inside an open transaction it joins that transaction.
    /// </summary>
    private async Task<string> TradeAsync(string refreshToken, CancellationToken cancellationToken)
    {
        string hash = TokenHashes.Of(refreshToken);
        await using IDbContextTransaction? transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
        await db.HoldProviderTokenAsync(hash, cancellationToken);
        DateTimeOffset now = clock.GetUtcNow();
        DateTimeOffset reusableSince = now - ProviderTokenTrade.REUSE_WINDOW;
        string? given = await db.ProviderTokenTrades
            .Where(trade => trade.TradedTokenHash == hash && trade.TradedAt > reusableSince)
            .Select(trade => trade.EncryptedGivenToken)
            .SingleOrDefaultAsync(cancellationToken);
        if (given is not null)
            return secrets.Decrypt(given);

        string traded = await client.RefreshAsync(await connections.OpenAsync(cancellationToken), refreshToken, cancellationToken);
        if (traded == refreshToken)
            return traded;

        await db.ProviderTokenTrades.Where(trade => trade.TradedAt <= reusableSince || trade.TradedTokenHash == hash).ExecuteDeleteAsync(CancellationToken.None);
        db.ProviderTokenTrades.Add(new ProviderTokenTrade { TradedTokenHash = hash, EncryptedGivenToken = secrets.Encrypt(traded), TradedAt = now });
        await db.SaveChangesAsync(CancellationToken.None);
        if (transaction is not null)
            await transaction.CommitAsync(CancellationToken.None);
        return traded;
    }
}
