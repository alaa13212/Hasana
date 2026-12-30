namespace Hasana.Application.DailyRoutines;

/// <summary>A person's own Daily routine as it stands now, and the <paramref name="FinishedDay" />, if any, whose steps are all done.</summary>
/// <param name="Steps">The steps in order; none, like the <paramref name="Deadline" />, unless the phase is <see cref="DailyRoutinePhase.Open" />.</param>
/// <param name="BeginsIn">How long it is until today's routine begins; null when it is not to come today.</param>
public sealed record DailyRoutineView(DailyRoutinePhase Phase, IReadOnlyList<DailyRoutineStepView> Steps, TimeSpan? BeginsIn = null, DateOnly? FinishedDay = null, DailyRoutineDeadline? Deadline = null)
{
    /// <summary>About how many minutes one thing left takes.</summary>
    private const decimal MINUTES_EACH = 0.4m;

    /// <summary>No routine now.</summary>
    public static readonly DailyRoutineView NONE = new(DailyRoutinePhase.None, []);

    /// <summary>How many steps are done.</summary>
    public int DoneCount => Steps.Count(step => step.IsDone);

    /// <summary>About how many minutes what is left takes, at least 1.</summary>
    public int MinutesLeft => Math.Max(1, (int)Math.Round(Steps.Sum(step => step.LeftCount) * MINUTES_EACH, MidpointRounding.AwayFromZero));

    /// <summary>The first step that is not done; null when there is none.</summary>
    public DailyRoutineStepView? NextStep => Steps.FirstOrDefault(step => !step.IsDone);

    /// <summary>Today's routine, which begins in <paramref name="wait" />.</summary>
    public static DailyRoutineView Beginning(TimeSpan wait) => NONE with { BeginsIn = wait };

    /// <summary>The routine with <paramref name="steps" />, of which some are left, to be finished by <paramref name="deadline" />.</summary>
    public static DailyRoutineView Open(IReadOnlyList<DailyRoutineStepView> steps, DailyRoutineDeadline deadline) => new(DailyRoutinePhase.Open, steps, Deadline: deadline);

    /// <summary>The routine of <paramref name="day" /> with every step done, whether or not a screen told the person.</summary>
    public static DailyRoutineView Finished(DateOnly day, bool isSaid) => new(isSaid ? DailyRoutinePhase.Finished : DailyRoutinePhase.FinishedUnsaid, [], FinishedDay: day);
}
