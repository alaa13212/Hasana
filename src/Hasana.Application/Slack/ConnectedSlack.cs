using Hasana.Domain.Slack;

namespace Hasana.Application.Slack;

/// <summary>The connected Slack workspace, the client ID of the app in it, and why nothing is sent there, null while messages go out.</summary>
public sealed record ConnectedSlack(string WorkspaceName, string ClientId, SlackProblem? Problem)
{
    public static ConnectedSlack From(SlackConnection connection) => new(connection.WorkspaceName, connection.ClientId, connection.Problem);
}
