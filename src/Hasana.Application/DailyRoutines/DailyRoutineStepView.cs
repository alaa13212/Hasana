using Hasana.Domain.DailyRoutines;

namespace Hasana.Application.DailyRoutines;

/// <summary>A step of the Daily routine with how many things are left in it.</summary>
public sealed record DailyRoutineStepView(DailyRoutineStep Step, int LeftCount)
{
    /// <summary>Whether nothing is left in it.</summary>
    public bool IsDone => LeftCount == 0;

    /// <summary><paramref name="step" /> with <paramref name="leftCount" /> things left.</summary>
    public static DailyRoutineStepView Of(DailyRoutineStep step, int leftCount) => new(step, leftCount);
}
