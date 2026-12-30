using Hasana.Domain.Extensions;

namespace Hasana.Application.Slack;

/// <summary>The pages about Slack, one of which Slack sends the browser back to.</summary>
public static class SlackRoutes
{
    /// <summary>The page where a workspace admin connects Slack.</summary>
    public const string SETTINGS_PAGE = "/admin/slack";

    /// <summary>The query of <see cref="SETTINGS_PAGE" /> that names the Daily check to show.</summary>
    public const string CHECK_QUERY = "check";

    /// <summary>The page where a person links their Slack account, which Slack sends the browser back to.</summary>
    public const string NOTICE_CHANNELS_PAGE = "/notice-channels";

    /// <summary>The path that shows the settings of the Daily check with <paramref name="checkId" />.</summary>
    public static string PathOfCheck(long checkId) => $"{SETTINGS_PAGE}?{CHECK_QUERY}={checkId.ToInvariantString()}";
}
