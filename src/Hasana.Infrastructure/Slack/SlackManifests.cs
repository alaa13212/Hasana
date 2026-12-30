using System.Text.Encodings.Web;
using System.Text.Json;
using Hasana.Application.DailyChecks;
using Hasana.Application.Slack;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Slack;

/// <summary>Writes the manifests Slack makes an install's app from.</summary>
internal static class SlackManifests
{
    private const string CREATE_ADDRESS = "https://api.slack.com/apps?new_app=1";
    private const string MANIFEST_PARAMETER = "manifest_json";
    private const string APP_NAME = "Hasana";

    private static readonly JsonSerializerOptions JSON = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, WriteIndented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The manifest of the app for the install at <paramref name="root" />, which can write to people and sign them in, and with <paramref name="hasDailyChecks" /> read channels, their members, their messages and people's names, and nothing else.</summary>
    public static SlackManifest Of(string root, bool hasDailyChecks)
    {
        string[] permissions = hasDailyChecks ? [SlackPermissions.WRITE, .. SlackPermissions.FOR_DAILY_CHECKS] : [SlackPermissions.WRITE];
        string json = JsonSerializer.Serialize(new
        {
            DisplayInformation = new { Name = APP_NAME },
            Features = new
            {
                AppHome = new { HomeTabEnabled = false, MessagesTabEnabled = true, MessagesTabReadOnlyEnabled = true },
                BotUser = new { DisplayName = APP_NAME, AlwaysOnline = true },
            },
            OauthConfig = new { RedirectUrls = new[] { root + SlackRoutes.NOTICE_CHANNELS_PAGE }, Scopes = new { Bot = permissions } },
            Settings = new { OrgDeployEnabled = false, SocketModeEnabled = false, TokenRotationEnabled = false },
        }, JSON);
        return new SlackManifest(json, QueryStrings.Append(CREATE_ADDRESS, (MANIFEST_PARAMETER, json)));
    }
}
