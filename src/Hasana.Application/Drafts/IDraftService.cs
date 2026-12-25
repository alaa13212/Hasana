using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Drafts;

[RemoteService]
public interface IDraftService
{
    /// <summary>The caller's draft on a task; none when there is none or the task is one they may not read.</summary>
    Task<FoundDraft> GetDraftAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>
    ///     Keeps the text as the caller's draft and answers its version; 0 when none stands because it is empty. Refuses with <see cref="Refusal.UnknownTask" />,
    ///     <see cref="Refusal.DraftGone" /> or a too-long text.
    /// </summary>
    Task<long> SaveDraftAsync(SaveDraftForm form, CancellationToken cancellationToken);

    /// <summary>Throws away the caller's draft on a task, releasing the files uploaded for it; nothing happens when there is none.</summary>
    Task DiscardDraftAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>The caller's drafts of comments on tasks they may read and of Forms, most recently saved first.</summary>
    Task<IReadOnlyList<DraftSummary>> GetMyDraftsAsync(CancellationToken cancellationToken);
}
