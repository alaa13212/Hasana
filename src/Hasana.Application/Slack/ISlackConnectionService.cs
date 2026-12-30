using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Slack;

/// <summary>The organisation's connection to Slack; for workspace admins only.</summary>
[RemoteService]
public interface ISlackConnectionService
{
    Task<SlackSettings> GetSettingsAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Connects the Slack workspace of the form's bot token, in place of the one before, if any. Slack links, ties and Daily checks are kept when it is the same workspace, and deleted when it is another.
    ///     Refuses with <see cref="Refusal.SlackNeedsHttps" /> on an install without an https address, with <see cref="Refusal.SlackTokenRefused" />, <see cref="Refusal.NotSlackBotToken" />
    ///     or <see cref="Refusal.SlackClientRefused" /> keys Slack rejects, and with <see cref="Refusal.SlackUnreachable" /> while it does not answer.
    /// </summary>
    Task<SlackSettings> SaveKeysAsync(SlackKeysForm form, CancellationToken cancellationToken);

    /// <summary>Deletes the keys, every Slack link, every tie, every Daily check and the messages still waiting.</summary>
    Task<SlackSettings> DisconnectAsync(CancellationToken cancellationToken);
}
