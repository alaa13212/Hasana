using System.Collections.Frozen;
using Hasana.Domain.DailyChecks;
using Hasana.Infrastructure.Slack;

namespace Hasana.Infrastructure.DailyChecks;

/// <summary>What Slack's codes say keeps a Daily check from running.</summary>
internal static class DailyCheckProblems
{
    private static readonly FrozenDictionary<string, DailyCheckProblem> PROBLEMS = new Dictionary<string, DailyCheckProblem>
    {
        ["not_in_channel"] = DailyCheckProblem.AppNotInChannel,
        ["is_archived"] = DailyCheckProblem.ChannelArchived,
        ["channel_not_found"] = DailyCheckProblem.ChannelNotFound,
        ["restricted_action"] = DailyCheckProblem.PostingRestricted,
        ["restricted_action_read_only_channel"] = DailyCheckProblem.PostingRestricted,
        ["restricted_action_thread_only_channel"] = DailyCheckProblem.PostingRestricted,
        ["channel_is_limited_access"] = DailyCheckProblem.PostingRestricted,
    }.ToFrozenDictionary();

    /// <summary>What <paramref name="error" />, which says nothing of the token itself, says is wrong.</summary>
    public static DailyCheckProblem Of(string error) =>
        SlackErrors.OF_PERMISSION.Contains(error) ? DailyCheckProblem.PermissionMissing : PROBLEMS.GetValueOrDefault(error, DailyCheckProblem.Refused);
}
