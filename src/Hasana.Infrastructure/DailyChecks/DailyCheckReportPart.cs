using Hasana.Infrastructure.Slack;

namespace Hasana.Infrastructure.DailyChecks;

/// <summary>One message of a report: the paragraphs above its table, the table, and Slack's ids of the accounts in the table.</summary>
internal sealed record DailyCheckReportPart(IReadOnlyList<string> Opening, SlackTable Table, IReadOnlyList<string> AccountIds);
