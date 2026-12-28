using Hasana.Application.Agents;
using Hasana.Application.Refusals;
using Hasana.Application.Slack;
using Hasana.Application.Validation;
using Hasana.Domain.Inbox;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Domain.Slack;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Secrets;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Slack;

internal sealed class SlackConnectionService(HasanaDbContext db, ISlackClient client, IOrganisationSecrets secrets, ICurrentPerson currentPerson, IConfiguredAddress address, TimeProvider clock) : ISlackConnectionService
{
    public async Task<SlackSettings> GetSettingsAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        return SettingsOf(await db.SlackConnections.AsNoTracking().SingleOrDefaultAsync(cancellationToken));
    }

    public async Task<SlackSettings> SaveKeysAsync(SlackKeysForm form, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(form);
        if (!address.IsHttps)
            throw new RefusedException(Refusal.SlackNeedsHttps);

        string token = form.BotToken.Trim();
        SlackApp app = new(form.ClientId.Trim(), form.ClientSecret.Trim());
        (string encryptedToken, string encryptedSecret) = (secrets.Encrypt(token, SecretPlace.SLACK_TOKEN), secrets.Encrypt(app.Secret, SecretPlace.SLACK_CLIENT_SECRET));
        SlackTokenAnswer workspace = await CheckTokenAsync(token, cancellationToken);
        await CheckAppAsync(app, cancellationToken);

        return await ChangeAsync(before =>
        {
            SlackConnection connection = before ?? db.SlackConnections.Add(new SlackConnection()).Entity;
            bool isSameWorkspace = connection.WorkspaceId == workspace.WorkspaceId;
            connection.WorkspaceId = workspace.WorkspaceId!;
            connection.WorkspaceName = workspace.WorkspaceName ?? workspace.WorkspaceId!;
            connection.EncryptedToken = encryptedToken;
            connection.ClientId = app.ClientId;
            connection.EncryptedClientSecret = encryptedSecret;
            connection.Problem = null;
            connection.PausedUntil = null;
            return new ChangedConnection(connection, isSameWorkspace);
        }, cancellationToken);
    }

    public Task<SlackSettings> DisconnectAsync(CancellationToken cancellationToken) => ChangeAsync(before =>
    {
        if (before is not null)
            db.SlackConnections.Remove(before);

        return new ChangedConnection(null, ShouldKeepLinks: false);
    }, cancellationToken);

    /// <summary>What Slack says of the bot <paramref name="token" />; refuses one it does not know, a person's, and while it does not answer.</summary>
    private async Task<SlackTokenAnswer> CheckTokenAsync(string token, CancellationToken cancellationToken)
    {
        SlackReply<SlackTokenAnswer> reply = await client.AskAboutTokenAsync(token, cancellationToken);
        return reply.Answer switch
        {
            null => throw new RefusedException(Refusal.SlackUnreachable),
            { IsOk: false } or { WorkspaceId: null } => throw new RefusedException(Refusal.SlackTokenRefused),
            { BotId: null } => throw new RefusedException(Refusal.NotSlackBotToken),
            _ => reply.Answer,
        };
    }

    /// <summary>Refuses an <paramref name="app" /> whose client ID or secret Slack rejects, tried with the code of no sign-in, and while Slack does not answer.</summary>
    private async Task CheckAppAsync(SlackApp app, CancellationToken cancellationToken)
    {
        SlackReply<SlackSignInTokens> reply = await client.RedeemAsync(new SlackCode(RandomTokens.Create(), address.Root + SlackRoutes.NOTICE_CHANNELS_PAGE, app), cancellationToken);
        if (reply.Answer is null)
            throw new RefusedException(Refusal.SlackUnreachable);
        if (reply.Answer.Error is { } error && SlackErrors.OF_CLIENT.Contains(error))
            throw new RefusedException(Refusal.SlackClientRefused);
    }

    /// <summary>Has <paramref name="change" /> put another connection, null for none, in place of the one before, drops the messages still waiting, and records in the change list that the keys changed.</summary>
    private async Task<SlackSettings> ChangeAsync(Func<SlackConnection?, ChangedConnection> change, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        SlackConnection? after = null;
        await db.ChangeHoldingSlackAsync(async () =>
        {
            SlackConnection? before = await db.SlackConnections.SingleOrDefaultAsync(cancellationToken);
            bool hasBefore = before is not null;
            (after, bool shouldKeepLinks) = change(before);
            if (OrganisationSettingChange.OfKeys(OrganisationSetting.SlackConnection, new RecordedKeysChange(hasBefore, after is not null)) is { } entry)
            {
                entry.RecordAuthor(admin, clock.GetUtcNow());
                db.OrganisationSettingChanges.Add(entry);
            }

            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
            await db.DropDeliveriesAsync(delivery => delivery.Channel == NoticeChannel.Slack, cancellationToken);
            if (!shouldKeepLinks)
                await db.SlackLinks.ExecuteDeleteAsync(cancellationToken);
        });
        return SettingsOf(after);
    }

    private SlackSettings SettingsOf(SlackConnection? connection) => SlackSettings.From(connection, address.IsHttps ? SlackManifests.Of(address.Root!) : null);

    /// <summary>The connection after a change, null for none, and whether the Slack links stay.</summary>
    private readonly record struct ChangedConnection(SlackConnection? Connection, bool ShouldKeepLinks);
}
