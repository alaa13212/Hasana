namespace Hasana.Application.DailyChecks;

/// <summary>The permissions of the Slack app, by Slack's names of them.</summary>
public static class SlackPermissions
{
    /// <summary>To write to people, and to the channels the app was invited to.</summary>
    public const string WRITE = "chat:write";

    /// <summary>To see public channels and their members.</summary>
    public const string PUBLIC_CHANNELS = "channels:read";

    /// <summary>To see the private channels the app was invited to, and their members.</summary>
    public const string PRIVATE_CHANNELS = "groups:read";

    /// <summary>To see who posted in public channels the app was invited to.</summary>
    public const string PUBLIC_MESSAGES = "channels:history";

    /// <summary>To see who posted in private channels the app was invited to.</summary>
    public const string PRIVATE_MESSAGES = "groups:history";

    /// <summary>To see people's names and statuses, and which accounts are bots.</summary>
    public const string PEOPLE = "users:read";

    /// <summary>To see people's emails, by which ties are suggested.</summary>
    public const string EMAILS = "users:read.email";

    /// <summary>What a report needs of a public channel.</summary>
    private static readonly IReadOnlyList<string> OF_PUBLIC_CHANNELS = [PUBLIC_CHANNELS, PUBLIC_MESSAGES];

    /// <summary>What a report needs of a private channel.</summary>
    private static readonly IReadOnlyList<string> OF_PRIVATE_CHANNELS = [PRIVATE_CHANNELS, PRIVATE_MESSAGES];

    /// <summary>All that reports need, in channels of either kind.</summary>
    public static readonly IReadOnlyList<string> FOR_REPORTS = [WRITE, .. OF_PUBLIC_CHANNELS, .. OF_PRIVATE_CHANNELS, PEOPLE];

    /// <summary>All that the app is asked for while Daily checks are on, needed by reports or not.</summary>
    public static readonly IReadOnlyList<string> FOR_DAILY_CHECKS = [.. FOR_REPORTS, EMAILS];

    /// <summary>The permissions without which no report goes out in a channel that is private or, with <paramref name="isPrivate" /> false, public.</summary>
    public static IReadOnlyList<string> NeededIn(bool isPrivate) => [WRITE, PEOPLE, .. isPrivate ? OF_PRIVATE_CHANNELS : OF_PUBLIC_CHANNELS];
}
