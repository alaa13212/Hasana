namespace Hasana.Infrastructure.Inbox;

/// <summary>A Wizard round, the attachment with <paramref name="RoundId" /> on the task with <paramref name="TaskId" />, and the ids of the people told about it.</summary>
internal readonly record struct WizardRoundNotice(long TaskId, long RoundId, long[] PersonIds);
