namespace Hasana.Domain.DailyChecks;

/// <summary>Why a Daily check cannot run until somebody repairs it.</summary>
public enum DailyCheckProblem
{
    /// <summary>The Slack app is not in the channel.</summary>
    AppNotInChannel,

    /// <summary>The Slack app lacks a permission.</summary>
    PermissionMissing,

    /// <summary>The channel is archived.</summary>
    ChannelArchived,

    /// <summary>Slack does not show the app the channel: it was deleted, or is private and the app is not in it.</summary>
    ChannelNotFound,

    /// <summary>Only some may post in the channel, and the app may not.</summary>
    PostingRestricted,

    /// <summary>Slack refuses for a reason Hasana has no words for.</summary>
    Refused,
}
