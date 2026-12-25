using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Appreciations;

/// <remarks>Each refuses with <see cref="Refusal.UnknownTask" /> for a task the caller may not read.</remarks>
[RemoteService]
public interface IAppreciationService
{
    /// <summary>
    ///     Gives a task closed as Done or Approved the caller's Appreciation. Refuses with <see cref="Refusal.UnknownCelebration" />,
    ///     <see cref="Refusal.AppreciationByAssignee" />, <see cref="Refusal.AlreadyAppreciated" /> or <see cref="Refusal.TaskNotAppreciable" />.
    /// </summary>
    Task GiveAppreciationAsync(AppreciationForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Has the caller's Appreciation play something else, on a reopened task too. Refuses with <see cref="Refusal.UnknownCelebration" />,
    ///     <see cref="Refusal.AppreciationByAssignee" /> or <see cref="Refusal.UnknownAppreciation" />.
    /// </summary>
    Task ChangeAppreciationAsync(AppreciationForm form, CancellationToken cancellationToken);

    /// <summary>Takes the caller's Appreciation back, on a reopened task and as its assignee too; with none given it changes nothing.</summary>
    Task TakeBackAppreciationAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>
    ///     Marks the Appreciations of a task that thank the caller seen, with the Inbox item that tells of them unless it is snoozed, and gives those they had not
    ///     seen, the newest first.
    /// </summary>
    Task<IReadOnlyList<AppreciationView>> SeeAppreciationsAsync(long taskId, CancellationToken cancellationToken);
}
