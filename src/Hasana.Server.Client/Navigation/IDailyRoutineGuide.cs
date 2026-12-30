using Hasana.Application.DailyRoutines;
using Hasana.Domain.DailyRoutines;

namespace Hasana.Server.Client.Navigation;

/// <summary>The step of the Daily routine that the person opened the page on the screen for, and how the routine stands.</summary>
public interface IDailyRoutineGuide
{
    /// <summary>Runs when the step or how the routine stands may have changed.</summary>
    event EventHandler? Changed;

    /// <summary>The step the page was opened for from the routine; null on a page opened another way.</summary>
    DailyRoutineStep? Step { get; }

    /// <summary>Whether <see cref="Step" /> is done; false without one.</summary>
    bool IsStepDone { get; }

    /// <summary>Whether the page was opened for a step and every step of the day is done.</summary>
    bool IsRoutineDone { get; }

    /// <summary>The first step left; null when there is none.</summary>
    DailyRoutineStep? Next { get; }

    /// <summary>Notes that the person pressed the link to <paramref name="step" />, whose page the browser opens next.</summary>
    void Choose(DailyRoutineStep step);

    /// <summary>Notes that the person stays on the page after all, so the step whose link they pressed last does not open.</summary>
    void Stay();

    /// <summary>Takes over how the routine stands now.</summary>
    void Take(DailyRoutineView routine);

    /// <summary>Forgets the step the page was opened for, and the one whose link was pressed.</summary>
    void End();
}
