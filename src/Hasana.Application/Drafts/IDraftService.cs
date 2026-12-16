using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Drafts;

[RemoteService]
public interface IDraftService
{
    /// <summary>
    ///     The caller's draft of a kind on a task; none when there is none, the task is one they may not read, or, for a description,
    ///     one they may not change or the draft holds what the task's description already is.
    /// </summary>
    Task<FoundDraft> GetDraftAsync(DraftQuery query, CancellationToken cancellationToken);

    /// <summary>
    ///     Keeps the text as the caller's draft and answers its version; 0 when none stands because it is empty or a description the task
    ///     has. Refuses with <see cref="Refusal.UnknownTask" />, <see cref="Refusal.ProjectChangeNotAllowed" />, <see cref="Refusal.DraftGone" /> or a too-long text.
    /// </summary>
    Task<long> SaveDraftAsync(SaveDraftForm form, CancellationToken cancellationToken);

    /// <summary>Throws away the caller's draft, releasing the files uploaded for it; nothing happens when there is none.</summary>
    Task DiscardDraftAsync(DraftQuery query, CancellationToken cancellationToken);

    /// <summary>The caller's drafts on tasks they may read, a description's only while they may change the task, most recently saved first.</summary>
    Task<IReadOnlyList<DraftSummary>> GetMyDraftsAsync(CancellationToken cancellationToken);
}
