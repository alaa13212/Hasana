using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Secrets;
using Hasana.Infrastructure.Teams;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.SignIn;

/// <summary>Re-checks a session against its person's account state and the sign-in it came from.</summary>
internal sealed class SessionRechecks(
    HasanaDbContext db,
    IProviderConnections connections,
    IProviderClient client,
    IGroupMemberships groupMemberships,
    IOrganisationSecrets secrets,
    TimeProvider clock,
    ILogger<SessionRechecks> logger) : ISessionRechecks
{
    /// <summary>What the provider gave for each token traded here, by the token's hash, for a trade whose changes are made again.</summary>
    private readonly Dictionary<string, TradeAnswer> _answers = [];

    public async Task<SessionRecheck> RecheckAsync(SessionToRecheck session, CancellationToken cancellationToken)
    {
        Person? person = await db.People.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == session.PersonId && candidate.DeactivatedAt == null, cancellationToken);
        if (person is null)
            return SessionRecheck.ENDED;

        SessionSignIn signIn = session.SignIn;
        if (signIn.Method == SignInMethod.Password && await db.IsPasswordSignInOffAsync(cancellationToken))
            return SessionRecheck.ENDED;

        if (signIn.ProviderRefreshToken is { } refreshToken)
        {
            try
            {
                signIn = await TradeAsync(new Trade(person, signIn, refreshToken));
            }
            catch (RefusedException refused)
            {
                logger.LogWarning("Session re-check failed at the sign-in provider for PersonId={PersonId} Reason={Reason}", person.Id, refused.Reason);
                return SessionRecheck.ENDED;
            }
        }

        return await CheckGroupsAsync(signIn, cancellationToken);
    }

    /// <summary>
    ///     Ends a session from the provider whose groups are no longer current while they are the Team source; any other goes on, and
    ///     forgets when its groups were read while they are not.
    /// </summary>
    private async Task<SessionRecheck> CheckGroupsAsync(SessionSignIn signIn, CancellationToken cancellationToken)
    {
        if (await db.ReadTeamSourceAsync(cancellationToken) != TeamSource.ProviderGroups)
            return SessionRecheck.Continues(signIn with { GroupsReadAt = null });

        return !signIn.IsFromProvider || signIn.HasCurrentGroups(clock.GetUtcNow()) ? SessionRecheck.Continues(signIn) : SessionRecheck.ENDED;
    }

    /// <summary>
    ///     Trades the session's refresh token at the provider one request at a time, follows the groups in the answer and answers the
    ///     sign-in to hold from now on; a request holding a token traded less than <see cref="ProviderTokenTrade.REUSE_WINDOW" /> ago
    ///     gets what that trade gave and does neither. Inside an open transaction it joins that transaction.
    /// </summary>
    private async Task<SessionSignIn> TradeAsync(Trade trade)
    {
        SessionSignIn held = trade.SignIn;
        await db.ChangeHoldingProviderTokenAsync(trade.TokenHash, async () => held = await TradeHoldingAsync(trade));
        return held;
    }

    private async Task<SessionSignIn> TradeHoldingAsync(Trade trade)
    {
        string hash = trade.TokenHash;
        DateTimeOffset now = clock.GetUtcNow();
        DateTimeOffset reusableSince = now - ProviderTokenTrade.REUSE_WINDOW;
        ProviderTokenTrade? made = await db.ProviderTokenTrades.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.TradedTokenHash == hash && candidate.TradedAt > reusableSince);
        if (made is not null)
            return trade.SignIn with { ProviderRefreshToken = secrets.Decrypt(made.EncryptedGivenToken), GroupsReadAt = made.GroupsReadAt ?? trade.SignIn.GroupsReadAt };

        TradeAnswer answer = await AskProviderAsync(trade);
        string given = answer.Refresh.RefreshToken;
        DateTimeOffset? groupsReadAt = await TryFollowGroupsAsync(trade.Person, answer) ? now : null;
        if (given != trade.RefreshToken)
        {
            await db.ProviderTokenTrades.Where(old => old.TradedAt <= reusableSince || old.TradedTokenHash == hash).ExecuteDeleteAsync();
            db.ProviderTokenTrades.Add(new ProviderTokenTrade { TradedTokenHash = hash, EncryptedGivenToken = secrets.Encrypt(given), TradedAt = now, GroupsReadAt = groupsReadAt });
            await db.SaveChangesAsync();
        }

        return trade.SignIn with { ProviderRefreshToken = given, GroupsReadAt = groupsReadAt ?? trade.SignIn.GroupsReadAt };
    }

    /// <summary>What the provider gives for the token of <paramref name="trade" />, asked once however often the trade is made again.</summary>
    private async Task<TradeAnswer> AskProviderAsync(Trade trade)
    {
        if (_answers.TryGetValue(trade.TokenHash, out TradeAnswer? known))
            return known;

        OpenedProvider provider = await connections.OpenAsync(CancellationToken.None);
        TradeAnswer answer = new(provider, await client.RefreshAsync(provider, trade.RefreshToken, CancellationToken.None));
        _answers[trade.TokenHash] = answer;
        return answer;
    }

    /// <summary>
    ///     While the provider's groups are the Team source, sets the roles of <paramref name="person" /> from the groups in
    ///     <paramref name="answer" />; false when it names none. Refuses with <see cref="Refusal.ProviderSignInFailed" /> when its
    ///     ID token fails a check or is another person's.
    /// </summary>
    private async Task<bool> TryFollowGroupsAsync(Person person, TradeAnswer answer)
    {
        await db.HoldTeamSourceAsync(CancellationToken.None);
        if (await db.ReadTeamSourceAsync(CancellationToken.None) != TeamSource.ProviderGroups
            || await client.IdentifyAsync(answer.Provider, answer.Refresh) is not { } identity)
            return false;

        if (identity.Subject != person.ProviderSubject)
        {
            logger.LogWarning("Sign-in provider answered a session re-check with another person's ID token for PersonId={PersonId}", person.Id);
            throw new RefusedException(Refusal.ProviderSignInFailed);
        }

        if (identity.Groups is not { } groups)
            return false;

        await groupMemberships.FollowAsync(person, groups, CancellationToken.None);
        return true;
    }

    /// <summary>A trade of <paramref name="RefreshToken" /> for the session of <paramref name="Person" /> that came from <paramref name="SignIn" />.</summary>
    private sealed record Trade(Person Person, SessionSignIn SignIn, string RefreshToken)
    {
        /// <summary>The <see cref="TokenHashes.Of" /> of the token traded.</summary>
        public string TokenHash { get; } = TokenHashes.Of(RefreshToken);
    }

    private sealed record TradeAnswer(OpenedProvider Provider, ProviderRefresh Refresh);
}
