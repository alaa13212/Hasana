namespace Hasana.Infrastructure.DailyRoutines;

/// <summary>Whether a person has the step of Today's update on <paramref name="Today" /> now, or skipped the day.</summary>
/// <param name="BeginsIn">How long it is until they have the step; null when it is not to come today.</param>
internal sealed record DailyRoutineStanding(DateOnly Today, bool HasUpdateStep, bool IsSkipped, TimeSpan? BeginsIn);
