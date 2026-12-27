namespace Hasana.Application.Slack;

/// <summary>A person's Slack link in the connected workspace, null for none connected, and what keeps messages from everyone, null for nothing.</summary>
public sealed record SlackLinkView(string? WorkspaceName, SlackLinkState State, SlackObstacle? Obstacle)
{
    /// <summary>What everyone has while Slack is not connected.</summary>
    public static readonly SlackLinkView NOT_CONNECTED = new(null, SlackLinkState.None, null);

    public static SlackLinkView From(SlackLinkReadout readout) => new(readout.Connection.WorkspaceName, readout.Link switch
    {
        null => SlackLinkState.None,
        { IsRefused: true } => SlackLinkState.Refused,
        _ => SlackLinkState.Linked,
    }, readout.Obstacle);

    /// <summary>The view once the person's Slack account is not linked.</summary>
    public SlackLinkView Unlinked() => this with { State = SlackLinkState.None };
}
