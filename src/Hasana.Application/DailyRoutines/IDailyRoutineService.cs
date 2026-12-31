using Hasana.RemoteService;

namespace Hasana.Application.DailyRoutines;

/// <summary>The caller's own Daily routine, which nobody else reads.</summary>
[RemoteService]
public interface IDailyRoutineService
{
    /// <summary>The caller's routine as it stands now. The first read of a Working day from the Reminder hour on opens the day, unless nothing is left then.</summary>
    Task<DailyRoutineView> GetAsync(CancellationToken cancellationToken);

    /// <summary>Ends the caller's routine of today, which stays so until the next Working day; does nothing while they have none.</summary>
    Task SkipTodayAsync(CancellationToken cancellationToken);

    /// <summary>Notes that a screen told the caller that every step of today is done; does nothing while one is left.</summary>
    Task NoteDoneSaidAsync(CancellationToken cancellationToken);
}
