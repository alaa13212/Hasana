using Hasana.Domain.People;

namespace Hasana.Infrastructure.Inbox;

/// <summary>A Wizard round, the attachment with <paramref name="RoundId" /> on the task with <paramref name="TaskId" />, and the ids of the people told about it.</summary>
internal readonly record struct WizardRoundNotice(long TaskId, long RoundId, long[] PersonIds)
{
    /// <summary>Who did what is told; null for the caller.</summary>
    public Maker? Maker { get; init; }

    /// <summary>Whether the person who did it is told too when they are among them.</summary>
    public bool ShouldTellMaker { get; init; }
}
