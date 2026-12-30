namespace Hasana.Domain.Organisations;

/// <summary>The tie of a person to the Slack account shown as <paramref name="AccountName" />, made or else removed, as the change list records it.</summary>
public readonly record struct RecordedSlackTieChange(string PersonName, string AccountName, bool IsMade);
