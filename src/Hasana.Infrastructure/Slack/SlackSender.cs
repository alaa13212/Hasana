using Hasana.Application.Agents;
using Hasana.Domain.Slack;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Secrets;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Slack;

internal sealed class SlackSender(ISlackClient client, IOrganisationSecrets secrets, ISlackFailures failures, INoticeWriter writer, IConfiguredAddress address, ILogger<SlackSender> logger) : ISlackSender
{
    public async Task<SendingTrouble?> SendAsync(OpenSlackLink link, NoticeMessage message, CancellationToken cancellationToken)
    {
        if (!address.IsHttps)
        {
            logger.LogWarning("Slack message dropped: the install has no https address set.");
            return null;
        }

        if (FindToken(link.Connection) is not { } token)
        {
            await failures.StopAsync(link.Connection, SlackProblem.TokenUnreadable, cancellationToken);
            return null;
        }

        string text = SlackText.Of(message, new SlackTextLink(address.Root + message.Path, writer.WriteOpen(message.Language)));
        SlackReply<SlackAnswer> reply = await client.PostAsync(token, new SlackPost(link.Link.SlackUserId, text), cancellationToken);
        if (reply.Answer?.Error is { } error)
            await SettleAsync(link, error, cancellationToken);

        return reply.Trouble;
    }

    /// <summary>Stops what Slack refuses with <paramref name="error" />: every message, those of <paramref name="link" />, or only the one it was asked to send.</summary>
    private Task SettleAsync(OpenSlackLink link, string error, CancellationToken cancellationToken)
    {
        if (SlackErrors.FindProblem(error) is { } problem)
        {
            logger.LogError("Slack messages stopped: Slack refuses the connection to Workspace={WorkspaceId} with Error={Error}.", link.Connection.WorkspaceId, error);
            return failures.StopAsync(link.Connection, problem, cancellationToken);
        }

        logger.LogWarning("Slack refused a message through SlackLinkId={SlackLinkId} with Error={Error}.", link.Link.Id, error);
        return SlackErrors.OF_PERSON.Contains(error) ? failures.RefuseLinkAsync(link.Link.Id, cancellationToken) : Task.CompletedTask;
    }

    /// <summary>The bot token of <paramref name="connection" />; null when it cannot be read, as after the install's secret key changed.</summary>
    private string? FindToken(SlackConnection connection)
    {
        try
        {
            return secrets.Decrypt(connection.EncryptedToken, SecretPlace.SLACK_TOKEN);
        }
        catch (Exception exception) when (UnreadableSecrets.Match(exception))
        {
            logger.LogError("Slack messages stopped: the bot token cannot be read with the install's Hasana__SecretKey. Enter the keys again. Reason={Reason}", exception.Message);
            return null;
        }
    }
}
