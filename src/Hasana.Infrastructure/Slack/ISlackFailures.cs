using Hasana.Domain.Slack;

namespace Hasana.Infrastructure.Slack;

/// <summary>Stops sending where Slack refuses, and tells those who can repair it, once until they do.</summary>
internal interface ISlackFailures
{
    /// <summary>Stops all Slack messages because of <paramref name="problem" /> with <paramref name="connection" /> and tells the workspace admins, unless its token was replaced or a problem noted meanwhile.</summary>
    Task StopAsync(SlackConnection connection, SlackProblem problem, CancellationToken cancellationToken);

    /// <summary>Stops the messages of the Slack link with <paramref name="linkId" /> and tells its person, unless that is done.</summary>
    Task RefuseLinkAsync(long linkId, CancellationToken cancellationToken);
}
