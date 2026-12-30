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

    /// <summary>To see people's names, and which accounts are bots.</summary>
    public const string PEOPLE = "users:read";

    /// <summary>What Daily checks need besides <see cref="WRITE" />.</summary>
    public static readonly IReadOnlyList<string> FOR_DAILY_CHECKS = [PUBLIC_CHANNELS, PRIVATE_CHANNELS, PUBLIC_MESSAGES, PRIVATE_MESSAGES, PEOPLE];
}
