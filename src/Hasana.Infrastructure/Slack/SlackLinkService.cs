using System.Globalization;
using System.Security.Cryptography;
using Hasana.Application.Agents;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Slack;
using Hasana.Application.Validation;
using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;
using Hasana.Domain.Slack;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Secrets;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Hasana.Infrastructure.Slack;

internal sealed class SlackLinkService(
    HasanaDbContext db,
    ISlackClient client,
    IOrganisationSecrets secrets,
    IChangeActor actor,
    ICurrentSession session,
    IConfiguredAddress address,
    IDataProtectionProvider protection,
    TimeProvider clock,
    ILogger<SlackLinkService> logger) : ISlackLinkService
{
    private const string STATE_PURPOSE = "Hasana sign-in with Slack";
    private const string AUTHORIZE_ADDRESS = "https://slack.com/openid/connect/authorize";
    private const string ISSUER = "https://slack.com";
    private const string WORKSPACE_PARAMETER = "team";
    private const string NONCE_CLAIM = "nonce";
    private const string USER_CLAIM = "https://slack.com/user_id";
    private const string WORKSPACE_CLAIM = "https://slack.com/team_id";

    /// <summary>How long a person has to sign in.</summary>
    private static readonly TimeSpan STATE_LIFETIME = TimeSpan.FromMinutes(15);

    private string ReturnAddress => address.Root + SlackRoutes.NOTICE_CHANNELS_PAGE;

    private IDataProtector Protector => protection.CreateProtector(STATE_PURPOSE);

    public async Task<SlackLinkView> GetAsync(CancellationToken cancellationToken)
    {
        long me = actor.RequirePersonId();
        if (await db.SlackConnections.AsNoTracking().SingleOrDefaultAsync(cancellationToken) is not { } connection)
            return SlackLinkView.NOT_CONNECTED;

        SlackLink? link = await db.SlackLinks.AsNoTracking().SingleOrDefaultAsync(held => held.PersonId == me, cancellationToken);
        return SlackLinkView.From(new SlackLinkReadout(connection, link, await FindObstacleAsync(connection, cancellationToken)));
    }

    public async Task<SlackSignIn> StartAsync(CancellationToken cancellationToken)
    {
        long me = actor.RequirePersonId();
        SlackConnection connection = await GetOpenConnectionAsync(cancellationToken);
        string nonce = RandomTokens.Create();
        string expiry = (clock.GetUtcNow() + STATE_LIFETIME).ToString("O", CultureInfo.InvariantCulture);
        return new SlackSignIn(QueryStrings.Append(AUTHORIZE_ADDRESS,
        [
            (OpenIdConnectParameterNames.ResponseType, OpenIdConnectResponseType.Code),
            (OpenIdConnectParameterNames.ClientId, connection.ClientId),
            (OpenIdConnectParameterNames.RedirectUri, ReturnAddress),
            (OpenIdConnectParameterNames.Scope, OpenIdConnectScope.OpenId),
            (OpenIdConnectParameterNames.State, Protector.Protect(string.Join('\n', me.ToInvariantString(), expiry, nonce))),
            (OpenIdConnectParameterNames.Nonce, nonce),
            (WORKSPACE_PARAMETER, connection.WorkspaceId),
        ]));
    }

    public async Task<SlackLinkView> CompleteAsync(SlackSignInAnswer answer, CancellationToken cancellationToken)
    {
        long me = actor.RequirePersonId();
        RefusalRules.Enforce(answer);
        string nonce = NonceIn(answer.State, me);
        SlackConnection connection = await GetOpenConnectionAsync(cancellationToken);
        SlackReply<SlackSignInTokens> reply = await client.RedeemAsync(new SlackCode(answer.Code, ReturnAddress, new SlackApp(connection.ClientId, SecretOf(connection))), cancellationToken);
        if (reply.Answer is not { } tokens)
            throw new RefusedException(Refusal.SlackUnreachable);
        if (tokens.IdToken is not { } idToken)
        {
            logger.LogWarning("Slack refused a sign-in with Error={Error}.", tokens.Error);
            throw new RefusedException(Refusal.SlackSignInFailed);
        }

        await LinkAsync(me, AccountIn(idToken, new ExpectedToken(connection.ClientId, nonce)), cancellationToken);
        return await GetAsync(cancellationToken);
    }

    public async Task<SlackLinkView> RemoveAsync(CancellationToken cancellationToken)
    {
        long me = actor.RequirePersonId();
        await db.ChangeHoldingSlackAsync(() => DeleteLinkAsync(me, cancellationToken));
        return await GetAsync(cancellationToken);
    }

    /// <summary>The Slack account an ID token names, once it is one Slack gave now, for <paramref name="expected" />.</summary>
    private SlackAccount AccountIn(string idToken, ExpectedToken expected)
    {
        JsonWebTokenHandler handler = new();
        if (handler.CanReadToken(idToken))
        {
            JsonWebToken token = handler.ReadJsonWebToken(idToken);
            if (token.Issuer == ISSUER && token.Audiences.Contains(expected.ClientId) && token.ValidTo > clock.GetUtcNow().UtcDateTime
                && token.TryGetPayloadValue(NONCE_CLAIM, out string? nonce) && nonce == expected.Nonce
                && token.TryGetPayloadValue(USER_CLAIM, out string? userId) && userId is not null
                && token.TryGetPayloadValue(WORKSPACE_CLAIM, out string? workspaceId) && workspaceId is not null)
                return new SlackAccount(workspaceId, userId);
        }

        logger.LogWarning("Slack gave a sign-in an ID token that is not for it.");
        throw new RefusedException(Refusal.SlackSignInFailed);
    }

    /// <summary>Links the person with <paramref name="me" /> to <paramref name="account" />, in place of the one before.</summary>
    private async Task LinkAsync(long me, SlackAccount account, CancellationToken cancellationToken)
    {
        SessionSignIn signIn = await session.GetSignInAsync();
        await db.ChangeHoldingSlackAsync(async () =>
        {
            await db.HoldPersonAsync(me, cancellationToken);
            if (!await db.People.AnyAsync(person => person.Id == me && person.DeactivatedAt == null, cancellationToken))
                throw new RefusedException(Refusal.UnknownPerson);

            await db.RequireCurrentSignInAsync(me, signIn, cancellationToken);
            SlackConnection connection = await GetOpenConnectionAsync(cancellationToken);
            if (connection.WorkspaceId != account.WorkspaceId)
                throw new RefusedException(Refusal.OtherSlackWorkspace);
            if (await db.SlackLinks.AnyAsync(link => link.SlackUserId == account.UserId && link.PersonId != me, cancellationToken))
                throw new RefusedException(Refusal.SlackAccountTaken);

            await DeleteLinkAsync(me, cancellationToken);
            db.SlackLinks.Add(new SlackLink { PersonId = me, SlackUserId = account.UserId });
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    private async Task DeleteLinkAsync(long personId, CancellationToken cancellationToken)
    {
        await db.DropDeliveriesAsync(delivery => delivery.Channel == NoticeChannel.Slack && delivery.InboxItem.RecipientId == personId, cancellationToken);
        await db.SlackLinks.Where(link => link.PersonId == personId).ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>The connection people can link through now; refuses for what keeps them from it.</summary>
    private async Task<SlackConnection> GetOpenConnectionAsync(CancellationToken cancellationToken)
    {
        SlackConnection connection = await db.SlackConnections.AsNoTracking().SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.SlackNotConnected);
        return await FindObstacleAsync(connection, cancellationToken) switch
        {
            null => connection,
            SlackObstacle.TurnedOff => throw new RefusedException(Refusal.SlackTurnedOff),
            SlackObstacle.NotWorking => throw new RefusedException(Refusal.SlackNotWorking),
            SlackObstacle.NeedsHttps => throw new RefusedException(Refusal.SlackNeedsHttps),
            { } other => throw new InvalidOperationException($"No refusal tells of {other}."),
        };
    }

    private async Task<SlackObstacle?> FindObstacleAsync(SlackConnection connection, CancellationToken cancellationToken)
    {
        if (!await db.Organisations.AnyAsync(organisation => organisation.IsSlackOn, cancellationToken))
            return SlackObstacle.TurnedOff;
        if (connection.Problem is not null)
            return SlackObstacle.NotWorking;

        return address.IsHttps ? null : SlackObstacle.NeedsHttps;
    }

    /// <summary>The nonce of the sign-in the person with <paramref name="me" /> started; refuses a <paramref name="state" /> that is not theirs or too old.</summary>
    private string NonceIn(string state, long me)
    {
        try
        {
            if (Protector.Unprotect(state).Split('\n') is [{ } person, { } expiry, { } nonce]
                && person.ParseInvariant<long>() == me
                && DateTimeOffset.Parse(expiry, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind) > clock.GetUtcNow())
                return nonce;
        }
        catch (CryptographicException)
        {
            logger.LogWarning("A sign-in with Slack came back with a state Hasana did not give.");
        }

        throw new RefusedException(Refusal.SlackSignInFailed);
    }

    /// <summary>The client secret of <paramref name="connection" />; refuses with <see cref="Refusal.SlackNotWorking" /> one that cannot be read, as after the install's secret key changed.</summary>
    private string SecretOf(SlackConnection connection)
    {
        try
        {
            return secrets.Decrypt(connection.EncryptedClientSecret);
        }
        catch (Exception exception) when (UnreadableSecrets.Match(exception))
        {
            logger.LogError("The Slack client secret cannot be read with the install's Hasana__SecretKey. Enter the keys again. Reason={Reason}", exception.Message);
            throw new RefusedException(Refusal.SlackNotWorking);
        }
    }

    /// <summary>Whom an ID token must be for, and the nonce of the sign-in it must carry.</summary>
    private readonly record struct ExpectedToken(string ClientId, string Nonce);

    /// <summary>An account in a Slack workspace, by Slack's ids.</summary>
    private readonly record struct SlackAccount(string WorkspaceId, string UserId);
}
