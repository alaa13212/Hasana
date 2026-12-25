using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Domain.Attachments;
using Hasana.Domain.Drafts;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Drafts;

internal sealed class DraftClearing(HasanaDbContext db, IJobQueue jobs, IChangeActor actor) : IDraftClearing
{
    public Task ClearAsync(long taskId, CancellationToken cancellationToken) => ClearAsync(me => db.Drafts.Of(me, taskId), cancellationToken);

    public Task ClearFormAsync(long formId, CancellationToken cancellationToken) => ClearAsync(me => db.Drafts.OfForm(me, formId), cancellationToken);

    public async Task RemoveAsync(Draft draft, CancellationToken cancellationToken)
    {
        List<Attachment> held = await db.Attachments.Where(attachment => attachment.DraftId == draft.Id).ToListAsync(cancellationToken);
        foreach (Attachment attachment in held.Where(attachment => attachment.IsDraft && attachment.DraftId == draft.Id))
            await ReleaseAsync(attachment, cancellationToken);

        db.Drafts.Remove(draft);
    }

    public async Task ReleaseAsync(Attachment attachment, CancellationToken cancellationToken)
    {
        db.Attachments.Remove(attachment);
        if (attachment.StorageKey is { } key)
            await jobs.EnqueueAsync(new ReleaseAttachmentContent(key), cancellationToken);
    }

    /// <summary>Removes the one draft <paramref name="find" /> finds of the caller, unless an agent calls.</summary>
    private async Task ClearAsync(Func<long, IQueryable<Draft>> find, CancellationToken cancellationToken)
    {
        if (actor.Kind == ActorKind.Person && await find(actor.RequirePersonId()).SingleOrDefaultAsync(cancellationToken) is { } draft)
            await RemoveAsync(draft, cancellationToken);
    }
}
