using Hasana.RemoteService;

namespace Hasana.Application.DailyRoutines;

/// <summary>The caller's own Daily routine, which nobody else reads.</summary>
[RemoteService]
public interface IDailyRoutineService
{
    /// <summary>
    ///     The caller's routine as it stands now. The first read of a Working day from the Reminder hour on decides whether anything is left that day, and the read that
    ///     finds every step done ends the day's routine.
    /// </summary>
    Task<DailyRoutineView> GetAsync(CancellationToken cancellationToken);

    /// <summary>Ends the caller's routine of today, which stays so until the next Working day; does nothing while they have none.</summary>
    Task SkipTodayAsync(CancellationToken cancellationToken);
}
