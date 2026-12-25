using Hasana.Domain.Inbox;

namespace Hasana.Domain.Goals;

/// <summary>What an open goal is to be reminded of now.</summary>
/// <param name="UpdateDueOn">The due day of the Status update it owes; null when it owes none.</param>
/// <param name="IsPeriodEnding">Whether its Goal period is ending.</param>
public readonly record struct DueGoalReminder(DateOnly? UpdateDueOn, bool IsPeriodEnding)
{
    /// <summary>The kind of notice that says it.</summary>
    public NoticeKind Kind => (UpdateDueOn, IsPeriodEnding) switch
    {
        (not null, true) => NoticeKind.GoalPeriodEndingWithUpdateDue,
        (not null, false) => NoticeKind.GoalStatusUpdateDue,
        _ => NoticeKind.GoalPeriodEnding,
    };
}
