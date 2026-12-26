namespace Hasana.Infrastructure.Inbox;

/// <summary>What the words of Inbox items may name to their reader: the ids of the Rules and of the Forms.</summary>
internal readonly record struct KnownNames(IReadOnlySet<long> RuleIds, IReadOnlySet<long> FormIds);
