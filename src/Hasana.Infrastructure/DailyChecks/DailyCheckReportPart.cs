using Hasana.Infrastructure.Slack;

namespace Hasana.Infrastructure.DailyChecks;

/// <summary>The table of one message of a report, and Slack's ids of the accounts in it.</summary>
internal sealed record DailyCheckReportPart(IReadOnlyList<string> AccountIds, SlackTable Table);
