using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Decisions;

/// <summary>
///     The Recorded decisions of projects: whoever may read a project reads them, and whoever may change it records, edits, withdraws and
///     reinstates them.
/// </summary>
[RemoteService]
public interface IRecordedDecisionService
{
    /// <summary>One Recorded decision in full; refuses with <see cref="Refusal.UnknownRecordedDecision" />.</summary>
    Task<RecordedDecisionView> GetAsync(long recordedDecisionId, CancellationToken cancellationToken);

    /// <summary>The Recorded decisions that link a task, on the projects the caller may read, newest first; refuses with <see cref="Refusal.UnknownTask" />.</summary>
    Task<IReadOnlyList<RecordedDecisionSummary>> GetForTaskAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>
    ///     Records a decision and returns its id, telling those its why mentions. Refuses with <see cref="Refusal.UnknownProject" />,
    ///     <see cref="Refusal.ProjectChangeNotAllowed" />, <see cref="Refusal.UnknownPerson" />, <see cref="Refusal.UnknownTask" />,
    ///     <see cref="Refusal.DecidedOnInFuture" /> and <see cref="Refusal.TooManyRecordedDecisionLinks" />.
    /// </summary>
    Task<long> RecordAsync(RecordDecisionForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Changes a Recorded decision, keeping what it said in its history and telling those its why newly mentions. Refuses as
    ///     <see cref="RecordAsync" /> does, with <see cref="Refusal.UnknownRecordedDecision" />, and with
    ///     <see cref="Refusal.RecordedDecisionChanged" /> when it changed since the caller saw it.
    /// </summary>
    Task EditAsync(RecordedDecisionEditForm form, CancellationToken cancellationToken);

    /// <summary>Withdraws a Recorded decision; refuses with <see cref="Refusal.UnknownRecordedDecision" /> and <see cref="Refusal.ProjectChangeNotAllowed" />.</summary>
    Task WithdrawAsync(long recordedDecisionId, CancellationToken cancellationToken);

    /// <summary>Reinstates a withdrawn Recorded decision; refuses with <see cref="Refusal.UnknownRecordedDecision" /> and <see cref="Refusal.ProjectChangeNotAllowed" />.</summary>
    Task ReinstateAsync(long recordedDecisionId, CancellationToken cancellationToken);
}
