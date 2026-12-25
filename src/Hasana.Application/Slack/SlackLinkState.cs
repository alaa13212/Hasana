namespace Hasana.Application.Slack;

/// <summary>Whether a person has a Slack link that messages go through.</summary>
public enum SlackLinkState
{
    /// <summary>They have none.</summary>
    None,

    Linked,

    /// <summary>They have one, and Slack refuses messages to it.</summary>
    Refused,
}
