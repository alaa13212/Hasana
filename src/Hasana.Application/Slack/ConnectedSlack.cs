using Hasana.Domain.Slack;

namespace Hasana.Application.Slack;

/// <summary>The connected Slack workspace, and why nothing is sent there, null while messages go out.</summary>
public sealed record ConnectedSlack(string WorkspaceName, SlackProblem? Problem)
{
    public static ConnectedSlack From(SlackConnection connection) => new(connection.WorkspaceName, connection.Problem);
}
