namespace Hasana.Application.DailyChecks;

/// <summary>The organisation's Daily checks, whether they are on, and whether Slack messages are, without which no report goes out.</summary>
public sealed record DailyCheckSettings(bool IsOn, bool IsSlackOn, IReadOnlyList<DailyCheckView> Checks);
