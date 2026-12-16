using Hasana.Application.Attachments;
using Hasana.Application.Drafts;
using Hasana.Application.Jobs;
using Hasana.Application.SignIn;
using Hasana.Domain.Attachments;
using Hasana.Domain.Drafts;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Drafts;

internal sealed class DraftClearing(HasanaDbContext db, IJobQueue jobs, ICurrentSession session) : IDraftClearing
{
    public async Task ClearAsync(long taskId, DraftKind kind, CancellationToken cancellationToken)
    {
        if (session.IsAgent)
            return;

        long me = session.RequirePersonId();
        Draft? draft = await db.Drafts.Of(me, new DraftQuery { TaskId = taskId, Kind = kind }).SingleOrDefaultAsync(cancellationToken);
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

    public async Task ReleaseAsync(Attachment attachment, CancellationToken cancellationToken)
    {
        db.Attachments.Remove(attachment);
        if (attachment.StorageKey is { } key)
            await jobs.EnqueueAsync(new ReleaseAttachmentContent(key), cancellationToken);
    }
}
