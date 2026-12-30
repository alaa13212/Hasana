using Hasana.Application.DailyRoutines;

namespace Hasana.Infrastructure.DailyRoutines;

/// <summary>Finds out how a person's Daily routine stands, and keeps how their day does.</summary>
internal interface IDailyRoutineKeeper
{
    /// <summary>The routine of the person with <paramref name="personId" /> as it stands now, whose day begins with it and ends once no step is left.</summary>
    Task<DailyRoutineView> ReadAsync(long personId, CancellationToken cancellationToken);

    /// <summary>Ends today's routine of the person with <paramref name="personId" /> when it is open and no step is left; does nothing for one not begun.</summary>
    Task FinishIfDoneAsync(long personId, CancellationToken cancellationToken);

    /// <summary>Ends today's routine of the person with <paramref name="personId" /> while a step is left.</summary>
    Task SkipTodayAsync(long personId, CancellationToken cancellationToken);

    /// <summary>Notes that a screen told the person with <paramref name="personId" /> that every step of today is done.</summary>
    Task NoteDoneSaidAsync(long personId, CancellationToken cancellationToken);

    /// <summary>The step of Today's update as the person with <paramref name="personId" /> has it now.</summary>
    Task<TodaysUpdateStep> ReadUpdateStepAsync(long personId, CancellationToken cancellationToken);

    /// <summary>Runs <paramref name="change" /> with <see cref="ReadUpdateStepAsync" />, which stays true until it is saved.</summary>
    Task ChangeHoldingUpdateStepAsync(long personId, Func<TodaysUpdateStep, Task> change, CancellationToken cancellationToken);

    /// <summary>Notes that the person with <paramref name="personId" /> was reminded today and saves what <paramref name="queue" /> adds, when the reminder is due, a step is left and none went out to them today; opens a day not begun.</summary>
    Task RemindAsync(long personId, Action queue, CancellationToken cancellationToken);

    /// <summary>What is left now of the routine that the person with <paramref name="personId" /> had at <paramref name="queuedAt" />; null when nothing is, its deadline has passed, the person is deactivated or the organisation has no reminder any more.</summary>
    Task<DailyRoutineLeft?> FindLeftAsync(long personId, DateTimeOffset queuedAt, CancellationToken cancellationToken);
}
