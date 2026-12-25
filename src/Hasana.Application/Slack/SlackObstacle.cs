namespace Hasana.Application.Slack;

/// <summary>What keeps Slack messages from everyone while Slack is connected.</summary>
public enum SlackObstacle
{
    /// <summary>A workspace admin turned them off.</summary>
    TurnedOff,

    /// <summary>Slack refuses the organisation's connection.</summary>
    NotWorking,

    /// <summary>The install has no https address, which signing in with Slack and the links in messages need.</summary>
    NeedsHttps,
}
