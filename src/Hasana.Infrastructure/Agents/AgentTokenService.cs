using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Hasana.Application.Agents;
using Hasana.Application.SignIn;
using Hasana.Domain.Agents;
using Hasana.Domain.Extensions;
using Hasana.Domain.SignIn;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Secrets;
using Hasana.Infrastructure.SignIn;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentTokenService(
    HasanaDbContext db,
    IAgentClients clients,
    ISessionRechecks rechecks,
    IPasswordSignIns passwordSignIns,
    IOrganisationSecrets secrets,
    INoticeProducer notices,
    IHasanaAddress hasana,
    TimeProvider clock,
    ILogger<AgentTokenService> logger) : IAgentTokenService
{
    private const char FAMILY_SEPARATOR = '.';
    private const int MIN_VERIFIER_LENGTH = 43;
    private const int MAX_VERIFIER_LENGTH = 128;

    /// <summary>How long a connection's last use goes without being written again.</summary>
    private static readonly TimeSpan USE_RECORDING_INTERVAL = TimeSpan.FromMinutes(1);

    private string Resource => hasana.Root + AgentAddresses.MCP_PATH;

    public async Task<RegisteredAgentClient> RegisterAsync(ClientRegistration registration, CancellationToken cancellationToken)
    {
        string[] returnAddresses = registration.ReturnAddresses?.ToArray() ?? [];
        if (returnAddresses.Length is 0 or > AgentClient.MAX_RETURN_ADDRESSES || !returnAddresses.All(RedirectAddress.IsAllowed))
        {
            throw new OAuthException(OAuthException.INVALID_REDIRECT_URI,
                $"Send 1 to {AgentClient.MAX_RETURN_ADDRESSES} redirect_uris, each an https address, a loopback http one or one with a scheme of the client's own such as desk://callback, without a fragment.");
        }

        string? name = registration.Name?.AsClientName();
        if (string.IsNullOrEmpty(name))
            name = RedirectAddress.PlaceOf(returnAddresses[0])!.CutTo(AgentClient.MAX_NAME_LENGTH);

        AgentClient client = new() { ClientId = RandomTokens.Create(), Name = name, ReturnAddresses = returnAddresses, RegisteredAt = clock.GetUtcNow() };
        if (await clients.IsBlockedAsync(client, cancellationToken))
            throw new OAuthException(OAuthException.INVALID_CLIENT_METADATA, "A workspace admin blocked this client.");

        await clients.AddAsync(client, cancellationToken);
        return new RegisteredAgentClient(client.ClientId, client.Name, client.ReturnAddresses, client.RegisteredAt);
    }

    public async Task<IssuedTokens> ExchangeAsync(CodeExchange exchange, CancellationToken cancellationToken)
    {
        if (exchange is not { Code: { } code, ClientId: not null, RedirectUri: not null, CodeVerifier: { } verifier } || !IsVerifier(verifier))
            throw new OAuthException(OAuthException.INVALID_REQUEST, "Send code, client_id, redirect_uri and code_verifier.");

        string hash = TokenHashes.Of(code);
        await AskAheadAsync(db.AgentAuthorizationCodes.Where(candidate => candidate.Hash == hash && candidate.SignInMethod == SignInMethod.Password)
            .Select(candidate => new SessionToRecheck(candidate.PersonId, new SessionSignIn(candidate.SignInMethod, candidate.SessionVersion, null, null))), cancellationToken);
        IssuedTokens? issued = null;
        await db.ChangeHoldingCodeAsync(hash, async () => issued = await TradeCodeAsync(hash, exchange, cancellationToken));
        return issued ?? throw InvalidGrant();
    }

    public async Task<IssuedTokens> RefreshAsync(TokenRefresh refresh, CancellationToken cancellationToken)
    {
        if (refresh.RefreshToken?.Split(FAMILY_SEPARATOR) is not [{ } family, { } secret] || refresh.ClientId is null)
            throw new OAuthException(OAuthException.INVALID_REQUEST, "Send refresh_token and client_id.");

        string familyHash = TokenHashes.Of(family);
        long id = await db.AgentConnections.Where(connection => connection.RefreshFamilyHash == familyHash).Select(connection => connection.Id)
            .SingleOrDefaultAsync(cancellationToken);
        await AskAheadAsync(db.AgentConnections.Where(connection => connection.Id == id && connection.EndedAt == null && connection.SignInMethod == SignInMethod.Password)
            .Select(connection => new SessionToRecheck(connection.PersonId, new SessionSignIn(connection.SignInMethod, connection.SessionVersion, null, null))), cancellationToken);
        IssuedTokens? issued = null;
        await db.ChangeHoldingConnectionAsync(id, async () => issued = await RotateAsync(id, new RefreshAttempt(family, secret, refresh), cancellationToken));
        return issued ?? throw InvalidGrant();
    }

    public Task RevokeAsync(TokenRevocation revocation, CancellationToken cancellationToken)
    {
        if (revocation is not { Token: { } token, ClientId: { } clientId })
            throw new OAuthException(OAuthException.INVALID_REQUEST, "Send token and client_id.");

        string familyHash = TokenHashes.Of(token.Split(FAMILY_SEPARATOR)[0]);
        string accessHash = TokenHashes.Of(token);
        return db.AgentConnections
            .Where(connection => connection.AgentClient.ClientId == clientId && (connection.RefreshFamilyHash == familyHash || connection.AccessTokenHash == accessHash))
            .EndAsync(clock.GetUtcNow(), cancellationToken);
    }

    public async Task<AgentIdentity?> AuthenticateAsync(string accessToken, CancellationToken cancellationToken)
    {
        string hash = TokenHashes.Of(accessToken);
        DateTimeOffset now = clock.GetUtcNow();
        AgentConnection? connection = await db.AgentConnections.AsNoTracking().Include(candidate => candidate.AgentClient)
            .SingleOrDefaultAsync(candidate => candidate.AccessTokenHash == hash, cancellationToken);
        if (connection is null || !connection.IsLive(now) || connection.AccessExpiresAt <= now || !connection.Resource.IsSameResource(Resource)
            || await clients.IsBlockedAsync(connection.AgentClient, cancellationToken))
            return null;

        if (now - connection.LastUsedAt >= USE_RECORDING_INTERVAL)
        {
            await db.AgentConnections.Where(candidate => candidate.Id == connection.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(candidate => candidate.LastUsedAt, now), cancellationToken);
        }

        return new AgentIdentity(connection.PersonId, connection.Access);
    }

    private static OAuthException InvalidGrant() => new(OAuthException.INVALID_GRANT, "The grant is invalid, expired, used or revoked.");

    private static bool IsVerifier(string verifier) =>
        verifier.Length is >= MIN_VERIFIER_LENGTH and <= MAX_VERIFIER_LENGTH && verifier.All(character => char.IsAsciiLetterOrDigit(character) || "-._~".Contains(character));

    private static bool IsAnswer(string verifier, string challenge) => CryptographicOperations.FixedTimeEquals(
        Encoding.ASCII.GetBytes(Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))),
        Encoding.ASCII.GetBytes(challenge));

    /// <summary>
    ///     Has the connection of <paramref name="issue" /> hold its sign-in and gives it a new refresh token of its family
    ///     and a new access token, which works no longer than the sign-in's groups stay current.
    /// </summary>
    private IssuedTokens IssueTokens(TokenIssue issue)
    {
        (AgentConnection connection, SessionSignIn signIn, string family) = issue;
        DateTimeOffset now = clock.GetUtcNow();
        string access = RandomTokens.Create();
        string secret = RandomTokens.Create();
        connection.AccessTokenHash = TokenHashes.Of(access);
        connection.AccessExpiresAt = signIn.NoLaterThanGroups(now + AgentConnection.ACCESS_TOKEN_LIFETIME);
        connection.RefreshSecretHash = TokenHashes.Of(secret);
        connection.EncryptedProviderToken = signIn.ProviderRefreshToken is { } token ? secrets.Encrypt(token.Value, SecretPlace.ProviderTokenOfConnection(connection.RefreshFamilyHash)) : null;
        connection.ProviderIssuer = signIn.ProviderRefreshToken?.Issuer;
        connection.GroupsReadAt = signIn.GroupsReadAt;
        return new IssuedTokens(access, connection.AccessExpiresAt - now, $"{family}{FAMILY_SEPARATOR}{secret}", AgentScopes.Of(connection.Access));
    }

    /// <summary>The tokens of a new connection for the code with <paramref name="hash" />; null when the code is good for none.</summary>
    private async Task<IssuedTokens?> TradeCodeAsync(string hash, CodeExchange exchange, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        AgentAuthorizationCode? code = await db.AgentAuthorizationCodes.Include(candidate => candidate.AgentClient).Include(candidate => candidate.Connection)
            .SingleOrDefaultAsync(candidate => candidate.Hash == hash, cancellationToken);
        if (code is null || code.AgentClient.ClientId != exchange.ClientId || code.ReturnAddress != exchange.RedirectUri
            || !IsAnswer(exchange.CodeVerifier!, code.CodeChallenge))
            return null;

        if (code.Connection is { } used)
        {
            logger.LogWarning("Authorization code used twice, ending ConnectionId={ConnectionId}", used.Id);
            used.End(now);
            await db.SaveChangesAsync(cancellationToken);
            return null;
        }

        if (exchange.Resource is { } resource && !code.Resource.IsSameResource(resource))
            throw new OAuthException(OAuthException.INVALID_TARGET, "The resource is not the one the code was issued for.");
        if (code.ExpiresAt <= now || await clients.IsBlockedAsync(code.AgentClient, cancellationToken))
            return null;

        SessionRecheck recheck = await RecheckAsync(code.PersonId, new SessionSignIn(code.SignInMethod, code.SessionVersion, HeldToken(code.ProviderIssuer, Decrypted(code.EncryptedProviderToken, SecretPlace.ProviderTokenOfCode(code.Hash))), code.GroupsReadAt), cancellationToken);
        if (!recheck.IsLive)
            return null;

        string family = RandomTokens.Create();
        AgentConnection connection = new()
        {
            PersonId = code.PersonId,
            AgentClientId = code.AgentClientId,
            ReturnAddress = code.ReturnAddress,
            Access = code.Access,
            Resource = code.Resource,
            ConnectedAt = now,
            LastUsedAt = now,
            RefreshFamilyHash = TokenHashes.Of(family),
            SignInMethod = code.SignInMethod,
            SessionVersion = code.SessionVersion,
        };
        IssuedTokens issued = IssueTokens(new TokenIssue(connection, recheck.SignIn, family));
        db.AgentConnections.Add(connection);
        code.Connection = connection;
        code.EncryptedProviderToken = null;
        code.ProviderIssuer = null;
        await notices.ProduceAgentConnectedAsync(connection, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return issued;
    }

    /// <summary>The next tokens of the connection with <paramref name="id" />; null when the refresh token is good for none.</summary>
    private async Task<IssuedTokens?> RotateAsync(long id, RefreshAttempt attempt, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        AgentConnection? connection = await db.AgentConnections.Include(candidate => candidate.AgentClient)
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        if (connection is null || connection.AgentClient.ClientId != attempt.Request.ClientId || !connection.IsLive(now))
            return null;

        if (connection.RefreshSecretHash != TokenHashes.Of(attempt.Secret))
        {
            logger.LogWarning("Refresh token used twice, ending ConnectionId={ConnectionId}", id);
            connection.End(now);
            await db.SaveChangesAsync(cancellationToken);
            return null;
        }

        if (attempt.Request.Resource is { } resource && !connection.Resource.IsSameResource(resource))
            throw new OAuthException(OAuthException.INVALID_TARGET, "The resource is not the one the connection is for.");

        SessionRecheck recheck = await clients.IsBlockedAsync(connection.AgentClient, cancellationToken)
            ? SessionRecheck.ENDED
            : await RecheckAsync(connection.PersonId, new SessionSignIn(connection.SignInMethod, connection.SessionVersion, HeldToken(connection.ProviderIssuer, Decrypted(connection.EncryptedProviderToken, SecretPlace.ProviderTokenOfConnection(connection.RefreshFamilyHash))), connection.GroupsReadAt), cancellationToken);
        if (!recheck.IsLive)
        {
            connection.End(now);
            await db.SaveChangesAsync(cancellationToken);
            return null;
        }

        IssuedTokens issued = IssueTokens(new TokenIssue(connection, recheck.SignIn, attempt.Family));
        await db.SaveChangesAsync(cancellationToken);
        return issued;
    }

    /// <summary>Has the sign-in provider asked what the re-checks of <paramref name="grants" />, all from a password, need, before a transaction opens.</summary>
    private async Task AskAheadAsync(IQueryable<SessionToRecheck> grants, CancellationToken cancellationToken)
    {
        foreach (SessionToRecheck grant in await grants.ToListAsync(cancellationToken))
            await passwordSignIns.AreOpenToAsync(grant.PersonId, grant.SignIn.Version, cancellationToken);
    }

    /// <summary>Re-checks a connection's person exactly as a session's is.</summary>
    private Task<SessionRecheck> RecheckAsync(long personId, SessionSignIn signIn, CancellationToken cancellationToken) =>
        rechecks.RecheckAsync(new SessionToRecheck(personId, signIn), cancellationToken);

    /// <summary>The refresh token <paramref name="token" /> that the provider with <paramref name="issuer" /> gave, or null when none is kept.</summary>
    private static ProviderRefreshToken? HeldToken(string? issuer, string? token) => token is null ? null : new ProviderRefreshToken(issuer ?? string.Empty, token);

    private string? Decrypted(string? encryptedProviderToken, SecretPlace place) => encryptedProviderToken is null ? null : secrets.Decrypt(encryptedProviderToken, place);

    private readonly record struct RefreshAttempt(string Family, string Secret, TokenRefresh Request);

    private readonly record struct TokenIssue(AgentConnection Connection, SessionSignIn SignIn, string Family);
}
