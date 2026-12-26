using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Drafts;

/// <summary>Keeps the answers a person gives to a Form until they send them.</summary>
[RemoteService]
public interface IFormDraftService
{
    /// <summary>The caller's draft of the Form whose link has <paramref name="key" />, open or closed; none when there is none.</summary>
    [SecretAnswer]
    Task<FoundFormDraft> GetFormDraftAsync(Guid key, CancellationToken cancellationToken);

    /// <summary>
    ///     Keeps the answers as the caller's draft of the Form, beside those it holds to questions the screen does not ask, and answers its version; 0 when none stands because nothing is answered. Refuses with <see cref="Refusal.UnknownForm" />,
    ///     <see cref="Refusal.DraftGone" />, <see cref="Refusal.AnswersTooLong" />, and with <see cref="Refusal.FormClosed" /> a first draft of a Form that takes no answers and any of a deleted one.
    /// </summary>
    Task<long> SaveFormDraftAsync(SaveFormDraftForm form, CancellationToken cancellationToken);

    /// <summary>Throws away the caller's draft of a Form, releasing the files uploaded for it; nothing happens when there is none.</summary>
    Task DiscardFormDraftAsync(long formId, CancellationToken cancellationToken);
}
