using Hasana.Domain.Attachments;
using Hasana.Domain.Drafts;

namespace Hasana.Infrastructure.Drafts;

/// <summary>Removes a person's drafts once what they held was saved or posted, or thrown away.</summary>
internal interface IDraftClearing
{
    /// <summary>Removes the caller's draft of <paramref name="kind" /> on the task, with the files uploaded for it that no comment took; nothing happens when there is none or an agent calls.</summary>
    Task ClearAsync(long taskId, DraftKind kind, CancellationToken cancellationToken);

    /// <summary>Removes <paramref name="draft" />, with the files uploaded for it that no comment took.</summary>
    Task RemoveAsync(Draft draft, CancellationToken cancellationToken);

    /// <summary>Removes <paramref name="attachment" /> and drops its file once nothing else refers to it.</summary>
    Task ReleaseAsync(Attachment attachment, CancellationToken cancellationToken);
}
