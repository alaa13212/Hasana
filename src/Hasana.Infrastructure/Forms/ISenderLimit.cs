using Hasana.Application.Refusals;
using Hasana.Domain.Forms;

namespace Hasana.Infrastructure.Forms;

/// <summary>The limit on how often one person signed in, or their agents, send the same Form.</summary>
internal interface ISenderLimit
{
    /// <summary>Refuses with <see cref="Refusal.FormSentTooOften" /> a sending of the Form that <see cref="CountAsync" /> would refuse now, before work is done for it; counts nothing.</summary>
    Task RequirePlaceAsync(long formId, CancellationToken cancellationToken);

    /// <summary>
    ///     Counts one more sending of <paramref name="form" /> by the caller, within a change that holds its project; refuses with <see cref="Refusal.FormSentTooOften" /> one past
    ///     <see cref="CountedSending.MAX_PER_PERSON" /> within <see cref="CountedSending.LIMITED_OVER" />. A change that is not saved counts none.
    /// </summary>
    Task CountAsync(Form form, CancellationToken cancellationToken);
}
