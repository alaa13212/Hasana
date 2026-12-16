using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Comments;

internal sealed class CommentWriter(HasanaDbContext db, INoticeProducer notices, ICurrentSession session, TimeProvider clock) : ICommentWriter
{
    public async Task<Comment> AddAsync(NewCommentForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        Comment added = new() { TaskId = form.TaskId, AuthorId = session.RequirePersonId(), IsByAgent = session.IsAgent, Body = form.Body.Trim(), CreatedAt = clock.GetUtcNow() };
        added.Mentions.AddRange(added.Body.Mentions().Select(link => link.ToMention()));
        db.Comments.Add(added);
        await AttachAsync(added, form, cancellationToken);
        await notices.ProduceMentionsAsync(added, cancellationToken);
        return added;
    }

    /// <summary>Puts on the comment the files its author uploaded for it and its links.</summary>
    private async Task AttachAsync(Comment comment, NewCommentForm form, CancellationToken cancellationToken)
    {
        List<long> ids = form.AttachmentIds.Distinct().ToList();
        List<Attachment> drafts = await db.Attachments
            .Where(draft => ids.Contains(draft.Id) && draft.IsDraft && draft.TaskId == comment.TaskId && draft.AddedById == comment.AuthorId)
            .ToListAsync(cancellationToken);
        if (drafts.Count != ids.Count)
            throw new RefusedException(Refusal.UnknownAttachment);

        foreach (Attachment draft in drafts)
        {
            draft.IsDraft = false;
            draft.DraftId = null;
            comment.Attachments.Add(draft);
        }

        foreach (NewLinkForm link in form.Links)
        {
            Attachment added = link.ToLink();
            added.TaskId = comment.TaskId;
            added.AddedById = comment.AuthorId;
            added.AddedAt = comment.CreatedAt;
            comment.Attachments.Add(added);
        }
    }
}
