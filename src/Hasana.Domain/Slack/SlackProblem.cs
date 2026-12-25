namespace Hasana.Domain.Slack;

/// <summary>Why Slack takes no messages from Hasana until a workspace admin repairs the connection.</summary>
public enum SlackProblem
{
    /// <summary>Slack does not know the bot token, or not from the server's address.</summary>
    TokenInvalid,

    /// <summary>The bot token was revoked, expired, or belongs to an account that was closed.</summary>
    TokenRevoked,

    /// <summary>The app may not write messages.</summary>
    ScopeMissing,

    /// <summary>The Slack workspace does not let the app in, or not post.</summary>
    AppRestricted,

    /// <summary>The app's Messages tab is off.</summary>
    MessagesTabOff,

    /// <summary>Hasana cannot read the stored token, as after its secret key changed.</summary>
    TokenUnreadable,
}
