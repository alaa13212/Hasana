using System.Collections.Frozen;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.Slack;

namespace Hasana.Infrastructure.Slack;

/// <summary>Slack's codes for why it did not do as asked, by whom they are about.</summary>
internal static class SlackErrors
{
    /// <summary>The code that says there is no such account.</summary>
    public const string NO_ACCOUNT = "user_not_found";

    /// <summary>The codes that say the app's client ID or secret is wrong.</summary>
    public static readonly FrozenSet<string> OF_CLIENT = new[] { "invalid_client", "invalid_client_id", "bad_client_secret", "unauthorized_client" }.ToFrozenSet();

    /// <summary>The codes that say only one account gets no messages.</summary>
    public static readonly FrozenSet<string> OF_PERSON = new[]
    {
        "channel_not_found", "is_archived", "user_disabled", NO_ACCOUNT, "user_not_visible", "cannot_dm_bot", "restricted_action_read_only_channel",
    }.ToFrozenSet();

    /// <summary>The codes of trouble that passes.</summary>
    public static readonly FrozenSet<string> PASSING = new[]
    {
        "ratelimited", "rate_limited", "message_limit_exceeded", "internal_error", "fatal_error", "service_unavailable", "request_timeout", "accesslimited", "team_added_to_org", "org_login_required",
        "fetch_members_failed", "external_channel_migrating", "invalid_cursor",
    }.ToFrozenSet();

    private static readonly FrozenDictionary<string, SlackProblem> PROBLEMS = new Dictionary<string, SlackProblem>
    {
        ["invalid_auth"] = SlackProblem.TokenInvalid,
        ["not_authed"] = SlackProblem.TokenInvalid,
        ["not_allowed_token_type"] = SlackProblem.TokenInvalid,
        ["token_revoked"] = SlackProblem.TokenRevoked,
        ["token_expired"] = SlackProblem.TokenRevoked,
        ["account_inactive"] = SlackProblem.TokenRevoked,
        ["missing_scope"] = SlackProblem.ScopeMissing,
        ["team_access_not_granted"] = SlackProblem.AppRestricted,
        ["app_access_restricted"] = SlackProblem.AppRestricted,
        ["restricted_action"] = SlackProblem.AppRestricted,
        ["access_denied"] = SlackProblem.AppRestricted,
        ["no_permission"] = SlackProblem.AppRestricted,
        ["enterprise_is_restricted"] = SlackProblem.AppRestricted,
        ["two_factor_setup_required"] = SlackProblem.AppRestricted,
        ["messages_tab_disabled"] = SlackProblem.MessagesTabOff,
    }.ToFrozenDictionary();

    /// <summary>The codes that say the app lacks a permission.</summary>
    public static readonly FrozenSet<string> OF_PERMISSION = new[] { "missing_scope", "invalid_types" }.ToFrozenSet();

    /// <summary>The codes that say the app cannot see or use one channel, and what each keeps a Daily check there from running for.</summary>
    public static readonly FrozenDictionary<string, DailyCheckProblem> OF_CHANNEL = new Dictionary<string, DailyCheckProblem>
    {
        ["channel_not_found"] = DailyCheckProblem.ChannelNotFound,
        ["not_in_channel"] = DailyCheckProblem.AppNotInChannel,
        ["is_archived"] = DailyCheckProblem.ChannelArchived,
        ["method_not_supported_for_channel_type"] = DailyCheckProblem.Refused,
        ["channel_is_limited_access"] = DailyCheckProblem.PostingRestricted,
        ["restricted_action"] = DailyCheckProblem.PostingRestricted,
        ["restricted_action_read_only_channel"] = DailyCheckProblem.PostingRestricted,
        ["restricted_action_thread_only_channel"] = DailyCheckProblem.PostingRestricted,
    }.ToFrozenDictionary();

    /// <summary>What <paramref name="code" /> says is wrong with the token itself; null when it is about something else.</summary>
    public static SlackProblem? FindTokenProblem(string code) => FindProblem(code) is { } problem and (SlackProblem.TokenInvalid or SlackProblem.TokenRevoked) ? problem : null;

    /// <summary>What <paramref name="code" /> says is wrong with the connection; null when it is about something else.</summary>
    public static SlackProblem? FindProblem(string code) => PROBLEMS.TryGetValue(code, out SlackProblem problem) ? problem : null;
}
