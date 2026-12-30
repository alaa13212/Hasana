using Hasana.Domain.Slack;
using Hasana.Infrastructure.Secrets;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Slack;

internal sealed class SlackTokens(IOrganisationSecrets secrets, ISlackFailures failures, ILogger<SlackTokens> logger) : ISlackTokens
{
    public async Task<string?> OpenAsync(SlackConnection connection, CancellationToken cancellationToken)
    {
        try
        {
            return secrets.Decrypt(connection.EncryptedToken, SecretPlace.SLACK_TOKEN);
        }
        catch (Exception exception) when (UnreadableSecrets.Match(exception))
        {
            logger.LogError("Slack messages stopped: the bot token cannot be read with the install's Hasana__SecretKey. Enter the keys again. Reason={Reason}", exception.Message);
        }

        await failures.StopAsync(connection, SlackProblem.TokenUnreadable, cancellationToken);
        return null;
    }
}
