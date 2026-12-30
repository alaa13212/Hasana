namespace Hasana.Application.DailyChecks;

/// <summary>What came of accepting suggested ties: every tie there is now, and Slack's ids of the accounts whose suggestion no longer held.</summary>
public sealed record AcceptedSlackTies(IReadOnlyList<SlackTieView> Ties, IReadOnlyList<string> LeftOutAccountIds);
