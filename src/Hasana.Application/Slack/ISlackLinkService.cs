using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Slack;

/// <summary>The caller's own Slack link; nobody sees another person's.</summary>
[RemoteService]
public interface ISlackLinkService
{
    /// <summary>The caller's Slack link and what keeps Slack messages from everyone.</summary>
    Task<SlackLinkView> GetAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Starts signing in with Slack. Refuses with <see cref="Refusal.SlackNotConnected" />, <see cref="Refusal.SlackTurnedOff" />, <see cref="Refusal.SlackNotWorking" />
    ///     or <see cref="Refusal.SlackNeedsHttps" />.
    /// </summary>
    [SecretAnswer]
    Task<SlackSignIn> StartAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Links the Slack account the caller signed in with, in place of the one before, if any. Refuses as <see cref="StartAsync" /> does, with <see cref="Refusal.SlackSignInFailed" />
    ///     a sign-in that is not the caller's, too old or not confirmed by Slack, with <see cref="Refusal.OtherSlackWorkspace" /> an account of another Slack workspace, and with
    ///     <see cref="Refusal.SlackAccountTaken" /> one another person is linked to.
    /// </summary>
    Task<SlackLinkView> CompleteAsync(SlackSignInAnswer answer, CancellationToken cancellationToken);

    /// <summary>Deletes the caller's Slack link and the messages still waiting for it.</summary>
    Task<SlackLinkView> RemoveAsync(CancellationToken cancellationToken);
}
