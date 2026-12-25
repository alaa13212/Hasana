namespace Hasana.Application.Slack;

/// <summary>The pages about Slack, one of which Slack sends the browser back to.</summary>
public static class SlackRoutes
{
    /// <summary>The page where a workspace admin connects Slack.</summary>
    public const string SETTINGS_PAGE = "/admin/slack";

    /// <summary>The page where a person links their Slack account, which Slack sends the browser back to.</summary>
    public const string NOTICE_CHANNELS_PAGE = "/notice-channels";
}
