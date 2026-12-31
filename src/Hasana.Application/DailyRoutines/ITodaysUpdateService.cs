using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.DailyRoutines;

/// <summary>The caller's own update of today, which nobody else reads and which is gone the next day.</summary>
[RemoteService]
public interface ITodaysUpdateService
{
    /// <summary>The text the caller saved today, or the one they begin from: the names of their open tasks due today.</summary>
    Task<TodaysUpdateView> GetAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Saves the text in place of the one before, which completes its step of the Daily routine; refuses with <see cref="Refusal.TodaysUpdateClosed" /> another day's
    ///     text and one while the caller has no routine with this step or skipped it before saving any,
    ///     and with <see cref="Refusal.TodaysUpdateSavedMeanwhile" /> one over another text than the saved one.
    /// </summary>
    Task SaveAsync(TodaysUpdateForm form, CancellationToken cancellationToken);
}
