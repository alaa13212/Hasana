using Hasana.Application.People;

namespace Hasana.Application.DailyChecks;

/// <summary>A member of a Daily check's channel who has neither a Slack link nor a tie, by Slack's id and name, and the person whose email the account has, null for none.</summary>
public sealed record UnrecognisedSlackAccount(string AccountId, string Name, PersonSummary? Suggestion);
