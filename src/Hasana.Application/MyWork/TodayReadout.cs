namespace Hasana.Application.MyWork;

/// <summary>
///     What is read beside a person's tasks due by <paramref name="Today" /> to show what they should see to today: the answers they owe of each kind
///     with one due, the intake items late with them and the Status updates they owe.
/// </summary>
public readonly record struct TodayReadout(DateOnly Today, IReadOnlyList<TodayAnswer> Answers, IReadOnlyList<TodayIntakeItem> Intake, IReadOnlyList<TodayStatusUpdate> StatusUpdates);
