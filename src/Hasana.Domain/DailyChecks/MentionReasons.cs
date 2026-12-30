namespace Hasana.Domain.DailyChecks;

/// <summary>The reasons to mention people one by one.</summary>
public static class MentionReasons
{
    /// <summary>Every reason, in the order they are listed.</summary>
    public static readonly IReadOnlyList<MentionReason> ALL = [MentionReason.NoDailyUpdate, MentionReason.NoFutureDue, MentionReason.Overdue];

    /// <summary>Each of <paramref name="reasons" /> in the order they are listed.</summary>
    public static IEnumerable<MentionReason> In(MentionReason reasons) => ALL.Where(reason => reasons.HasFlag(reason));
}
