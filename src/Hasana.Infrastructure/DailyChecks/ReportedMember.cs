namespace Hasana.Infrastructure.DailyChecks;

/// <summary>A member of the channel in the report of a Daily check: the Slack account, the name shown, and the figures of their tasks, null for one Hasana does not recognise.</summary>
internal sealed record ReportedMember(string AccountId, string Name, MemberFigures? Figures);
