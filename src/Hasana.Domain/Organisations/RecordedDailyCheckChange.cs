using Hasana.Domain.DailyChecks;

namespace Hasana.Domain.Organisations;

/// <summary>What a workspace admin made of the Daily check of the channel with <paramref name="ChannelName" />, as the change list records it; null where there was none before or after.</summary>
public readonly record struct RecordedDailyCheckChange(string ChannelName, DailyCheckValues? From, DailyCheckValues? To);
