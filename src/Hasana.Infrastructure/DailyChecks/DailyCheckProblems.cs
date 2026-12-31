using Hasana.Domain.DailyChecks;
using Hasana.Infrastructure.Slack;

namespace Hasana.Infrastructure.DailyChecks;

/// <summary>What Slack's codes say keeps a Daily check from running.</summary>
internal static class DailyCheckProblems
{
    /// <summary>What <paramref name="error" />, which says nothing of the token itself, says is wrong.</summary>
    public static DailyCheckProblem Of(string error) =>
        SlackErrors.OF_PERMISSION.Contains(error) ? DailyCheckProblem.PermissionMissing : SlackErrors.OF_CHANNEL.GetValueOrDefault(error, DailyCheckProblem.Refused);
}
