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
    IPasswordSignIns passwordSignIns,
    IOrganisationSecrets secrets,
    TimeProvider clock,
    ILogger<SessionRechecks> logger) : ISessionRechecks
{
    /// <summary>What the provider gave for each token traded here, by the token's hash, for a trade whose changes are made again.</summary>
    private readonly Dictionary<string, TradeAnswer> _answers = [];

    public async Task<SessionRecheck> RecheckAsync(SessionToRecheck session, CancellationToken cancellationToken)
    {
        if (await FindHolderAsync(session, cancellationToken) is not { IsDeactivated: false } person)
            return await EndAsync(session);

        SessionSignIn signIn = session.SignIn;
        if (signIn.Method == SignInMethod.Password && await db.IsPasswordSignInOffAsync(cancellationToken))
            return SessionRecheck.ENDED;

        if (signIn.ProviderRefreshToken is { } refreshToken)
        {
            try
            {
                signIn = await TradeAsync(new Trade(person, signIn, refreshToken), cancellationToken);
            }
            catch (RefusedException refused)
            {
                logger.LogWarning("Session re-check through the sign-in provider failed for PersonId={PersonId} Reason={Reason}", person.Id, refused.Reason);
                return await EndAsync(session);
            }

            if (await FindHolderAsync(session, cancellationToken) is not { IsDeactivated: false } current)
                return await EndAsync(session);

            person = current;
        }

        if (signIn.IsFromProvider && !await IsAllowedAsync(person, cancellationToken))
        {
            logger.LogInformation("Session re-check ended a provider session, its email domain is no longer allowed for PersonId={PersonId}", person.Id);
            return SessionRecheck.ENDED;
        }

        return await CheckGroupsAsync(session with { SignIn = signIn }, cancellationToken);
    }

    /// <summary>The person <paramref name="session" /> belongs to; null when their <see cref="Person.SessionVersion" /> was raised since its sign-in.</summary>
    private Task<Person?> FindHolderAsync(SessionToRecheck session, CancellationToken cancellationToken) => db.People.AsNoTracking().SingleOrDefaultAsync(
        candidate => candidate.Id == session.PersonId && candidate.SessionVersion == session.SignIn.Version, cancellationToken);

    /// <summary>The end of <paramref name="session" />, which says whether the person it belongs to is deactivated.</summary>
    private async Task<SessionRecheck> EndAsync(SessionToRecheck session) =>
        await FindHolderAsync(session, CancellationToken.None) is { IsDeactivated: true } ? SessionRecheck.DEACTIVATED : SessionRecheck.ENDED;

    /// <summary>Whether the connected provider's allowed email domains, as they are now, let <paramref name="person" /> sign in.</summary>
    private async Task<bool> IsAllowedAsync(Person person, CancellationToken cancellationToken) =>
        await db.SignInProviders.AsNoTracking().SingleOrDefaultAsync(cancellationToken) is { } provider && provider.Allows(person);

    /// <summary>
    ///     Ends, while the provider's groups are the Team source, a session from the provider whose groups are no longer current and one from a
    ///     password that <see cref="IPasswordSignIns" /> does not allow; any other goes on, and forgets when its groups were read while they are not.
    /// </summary>
    private async Task<SessionRecheck> CheckGroupsAsync(SessionToRecheck session, CancellationToken cancellationToken)
    {
        SessionSignIn signIn = session.SignIn;
        if (await db.ReadTeamSourceAsync(cancellationToken) != TeamSource.ProviderGroups)
            return SessionRecheck.Continues(signIn with { GroupsReadAt = null });

        bool isGoingOn = signIn.IsFromProvider
            ? signIn.HasCurrentGroups(clock.GetUtcNow())
            : signIn.Method != SignInMethod.Password || await passwordSignIns.AreOpenToAsync(session.PersonId, signIn.Version, cancellationToken);
        return isGoingOn ? SessionRecheck.Continues(signIn) : SessionRecheck.ENDED;
    }

    /// <summary>
    ///     Trades the session's refresh token one request at a time, follows the email and groups in the answer and answers the sign-in to hold;
    ///     a token traded less than <see cref="ProviderTokenTrade.REUSE_WINDOW" /> ago gives what that trade gave. It joins an open
    ///     transaction, and <paramref name="cancellationToken" /> stops it only until the token is sent to the provider.
    /// </summary>
    private async Task<SessionSignIn> TradeAsync(Trade trade, CancellationToken cancellationToken)
    {
        SessionSignIn held = trade.SignIn;
        await db.ChangeTogetherAsync(async () =>
        {
            CancellationToken untilAsked = _answers.ContainsKey(trade.TokenHash) ? CancellationToken.None : cancellationToken;
            await db.HoldProviderTokenAsync(trade.TokenHash, untilAsked);
            held = await TradeHoldingAsync(trade, untilAsked);
        });
        return held;
    }

    private async Task<SessionSignIn> TradeHoldingAsync(Trade trade, CancellationToken untilAsked)
    {
        SignInProvider provider = await FindGiverAsync(trade, untilAsked);
        string hash = trade.TokenHash;
        DateTimeOffset now = clock.GetUtcNow();
        DateTimeOffset reusableSince = now - ProviderTokenTrade.REUSE_WINDOW;
        ProviderTokenTrade? made = await db.ProviderTokenTrades.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.TradedTokenHash == hash && candidate.TradedAt > reusableSince, untilAsked);
        if (made is not null)
            return trade.SignIn with { ProviderRefreshToken = trade.RefreshToken with { Value = secrets.Decrypt(made.EncryptedGivenToken, SecretPlace.TokenGivenFor(hash)) }, GroupsReadAt = made.GroupsReadAt ?? trade.SignIn.GroupsReadAt };

        TradeAnswer answer = await AskProviderAsync(provider, trade, untilAsked);
        string given = answer.Refresh.RefreshToken;
        DateTimeOffset? groupsReadAt = (await TryFollowAsync(trade.Person, answer))?.GroupsReadAt(now);
        if (given != trade.RefreshToken.Value)
        {
            await db.ProviderTokenTrades.Where(old => old.TradedAt <= reusableSince || old.TradedTokenHash == hash).ExecuteDeleteAsync();
            db.ProviderTokenTrades.Add(new ProviderTokenTrade { TradedTokenHash = hash, EncryptedGivenToken = secrets.Encrypt(given, SecretPlace.TokenGivenFor(hash)), TradedAt = now, GroupsReadAt = groupsReadAt });
            await db.SaveChangesAsync();
        }

        return trade.SignIn with { ProviderRefreshToken = trade.RefreshToken with { Value = given }, GroupsReadAt = groupsReadAt ?? trade.SignIn.GroupsReadAt };
    }

    /// <summary>The connected provider when it gave the token of <paramref name="trade" />; refuses with <see cref="Refusal.ProviderSignInFailed" /> when another issuer, or none on record, did, and with <see cref="Refusal.NoSignInProvider" /> when none is connected.</summary>
    private async Task<SignInProvider> FindGiverAsync(Trade trade, CancellationToken cancellationToken)
    {
        SignInProvider connected = await connections.FindAsync(cancellationToken) ?? throw new RefusedException(Refusal.NoSignInProvider);
        if (trade.RefreshToken.Issuer == connected.Issuer)
            return connected;

        logger.LogWarning("Session re-check sent no refresh token, the connected provider is not on record as its giver for PersonId={PersonId} Issuer={Issuer} ConnectedIssuer={ConnectedIssuer}",
            trade.Person.Id, trade.RefreshToken.Issuer, connected.Issuer);
        throw new RefusedException(Refusal.ProviderSignInFailed);
    }

    /// <summary>What <paramref name="connected" /> gives for the token of <paramref name="trade" />, asked once however often the trade is made again.</summary>
    private async Task<TradeAnswer> AskProviderAsync(SignInProvider connected, Trade trade, CancellationToken untilAsked)
    {
        if (_answers.TryGetValue(trade.TokenHash, out TradeAnswer? known))
            return known;

        OpenedProvider provider = await connections.OpenAsync(connected, untilAsked);
        TradeAnswer answer = new(provider, await client.RefreshAsync(provider, trade.RefreshToken.Value, CancellationToken.None));
        _answers[trade.TokenHash] = answer;
        return answer;
    }

    /// <summary>
    ///     Notes the email <paramref name="answer" /> gives for <paramref name="person" /> and, while the provider's groups are the Team source,
    ///     sets their roles from it and answers whom it names; null when it sets none. Refuses an email that is not verified, and, while
    ///     the groups are the source, what <see cref="IdentifyAsync" /> refuses and an inactive person.
    /// </summary>
    private async Task<ProviderIdentity?> TryFollowAsync(Person person, TradeAnswer answer)
    {
        await db.HoldTeamSourceAsync(CancellationToken.None);
        bool isGroupsSource = await db.ReadTeamSourceAsync(CancellationToken.None) == TeamSource.ProviderGroups;
        ProviderIdentity? identity;
        try
        {
            identity = await IdentifyAsync(person, answer);
        }
        catch (RefusedException) when (!isGroupsSource)
        {
            return null;
        }

        if (isGroupsSource && identity?.Groups is not null)
            await db.HoldProjectsOwnedByAsync([person.Id], CancellationToken.None);

        if (identity?.Email is not null)
            await NoteEmailAsync(person, identity);

        if (!isGroupsSource || identity?.Groups is not { } groups)
            return null;

        await groupMemberships.FollowAsync(person, groups, CancellationToken.None);
        return identity;
    }

    /// <summary>
    ///     Whom the ID token of <paramref name="answer" /> names, or null when it has none; refuses one that fails a check or is not
    ///     that of <paramref name="person" /> with <see cref="Refusal.ProviderSignInFailed" />.
    /// </summary>
    private async Task<ProviderIdentity?> IdentifyAsync(Person person, TradeAnswer answer)
    {
        if (await client.IdentifyAsync(answer.Provider, answer.Refresh) is not { } identity)
            return null;

        if (identity.Subject != person.ProviderSubject)
        {
            logger.LogWarning("Sign-in provider answered a session re-check with another person's ID token for PersonId={PersonId}", person.Id);
            throw new RefusedException(Refusal.ProviderSignInFailed);
        }

        return identity;
    }

    /// <summary>Notes the email <paramref name="identity" /> gives for <paramref name="person" />, or nothing when the provider does not say whether it verified it; refuses one it has not.</summary>
    private Task NoteEmailAsync(Person person, ProviderIdentity identity)
    {
        if (identity.IsEmailVerified is null)
            return Task.CompletedTask;

        if (!identity.HasVerifiedEmail)
            throw new RefusedException(Refusal.ProviderEmailNotVerified);

        return db.People.Where(candidate => candidate.Id == person.Id && candidate.ProviderSubject == identity.Subject).NoteProviderEmailAsync(identity.Email, CancellationToken.None);
    }

    /// <summary>A trade of <paramref name="RefreshToken" /> for the session of <paramref name="Person" /> that came from <paramref name="SignIn" />.</summary>
    private sealed record Trade(Person Person, SessionSignIn SignIn, ProviderRefreshToken RefreshToken)
    {
        /// <summary>The <see cref="TokenHashes.Of" /> of the token traded.</summary>
        public string TokenHash { get; } = TokenHashes.Of(RefreshToken.Value);
    }

    private sealed record TradeAnswer(OpenedProvider Provider, ProviderRefresh Refresh);
}
