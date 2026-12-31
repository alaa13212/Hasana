namespace Hasana.Infrastructure.DailyRoutines;

/// <summary>The step of Today's update as a person has it: whether it is on for them now, and whether they skipped <paramref name="Today" />.</summary>
/// <param name="BeginsIn">How long it is until they have the step; null when it is not to come today.</param>
internal sealed record TodaysUpdateStep(DateOnly Today, bool IsOn, bool IsSkipped, TimeSpan? BeginsIn);
