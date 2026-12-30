namespace Hasana.Application.DailyChecks;

/// <summary>The members of the Daily checks' channels whom Hasana does not recognise, by name, and the names of the channels whose members Slack did not show.</summary>
public sealed record UnrecognisedSlackAccounts(IReadOnlyList<UnrecognisedSlackAccount> Accounts, IReadOnlyList<string> UnreadChannels);
