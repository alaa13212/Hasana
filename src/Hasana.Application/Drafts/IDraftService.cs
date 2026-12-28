using Hasana.Application.Refusals;
using Hasana.Domain.Drafts;
using Hasana.RemoteService;

namespace Hasana.Application.Drafts;

[RemoteService]
public interface IDraftService
{
    /// <summary>The caller's draft in a place; none when there is none or it belongs to what they may not read.</summary>
    Task<FoundDraft> GetDraftAsync(DraftPlace place, CancellationToken cancellationToken);

    /// <summary>
    ///     Keeps the text as the caller's draft and answers its version; 0 when none stands because it is empty. Refuses with <see cref="Refusal.DraftGone" />, for what it belongs to
    ///     that the caller may not read, for a text too long to post, or with <see cref="Refusal.TooManyCommentAttachments" /> when its files and links grow past what a comment takes.
    /// </summary>
    Task<long> SaveDraftAsync(SaveDraftForm form, CancellationToken cancellationToken);

    /// <summary>Throws away the caller's draft in a place, releasing the files uploaded for it; nothing happens when there is none.</summary>
    Task DiscardDraftAsync(DraftPlace place, CancellationToken cancellationToken);

    /// <summary>The caller's drafts on what they may read, most recently saved first.</summary>
    [SecretAnswer]
    Task<IReadOnlyList<DraftSummary>> GetMyDraftsAsync(CancellationToken cancellationToken);
}
