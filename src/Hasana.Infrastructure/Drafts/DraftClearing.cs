using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Application.LiveUpdates;
using Hasana.Domain.Attachments;
using Hasana.Domain.Drafts;
using Hasana.Domain.People;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Drafts;

internal sealed class DraftClearing(HasanaDbContext db, IWorkChanges changes, IJobQueue jobs, IChangeActor actor) : IDraftClearing
{
    public async Task ClearAsync(DraftPlace place, CancellationToken cancellationToken)
    {
        if (actor.Kind != ActorKind.Person)
            return;

        long me = actor.RequirePersonId();
        Draft? draft = await db.Drafts.Of(me, place).SingleOrDefaultAsync(cancellationToken);
        if (draft is not null)
            await RemoveAsync(draft, cancellationToken);
    }

    public async Task RemoveAsync(Draft draft, CancellationToken cancellationToken)
    {
        List<Attachment> held = await db.Attachments.Where(attachment => attachment.DraftId == draft.Id).ToListAsync(cancellationToken);
        foreach (Attachment attachment in held.Where(attachment => attachment.IsDraft && attachment.DraftId == draft.Id))
            await ReleaseAsync(attachment, cancellationToken);

        db.Drafts.Remove(draft);
    }

    public async Task RemoveOfFormAsync(long formId, CancellationToken cancellationToken)
    {
        IQueryable<Attachment> files = db.Attachments.IgnoreQueryFilters().Where(file => file.FormId == formId && file.IsDraft);
        IQueryable<Draft> drafts = db.Drafts.IgnoreQueryFilters().Where(draft => draft.FormId == formId);
        List<string> keys = await files.Where(file => file.StorageKey != null).Select(file => file.StorageKey!).ToListAsync(cancellationToken);
        List<long> authorIds = await drafts.Select(draft => draft.AuthorId).ToListAsync(cancellationToken);
        await changes.DeleteInBulkAsync(files, [], cancellationToken);
        await changes.DeleteInBulkAsync(drafts, authorIds.Select(authorId => new LiveItem(LiveItemKind.Drafts, authorId)).ToList(), cancellationToken);
        foreach (string key in keys)
            await jobs.EnqueueAsync(new ReleaseAttachmentContent(key), cancellationToken);
    }

    public async Task ReleaseAsync(Attachment attachment, CancellationToken cancellationToken)
    {
        db.Attachments.Remove(attachment);
        if (attachment.StorageKey is { } key)
            await jobs.EnqueueAsync(new ReleaseAttachmentContent(key), cancellationToken);
    }
}
