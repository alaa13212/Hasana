using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.People;
using Hasana.Domain.Search;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Comments;

internal sealed class CommentWriter(HasanaDbContext db, INoticeProducer notices, IMentionFollowing following, IMentionRelating relating, IChangeActor actor, IMarkdownText markdown, TimeProvider clock) : ICommentWriter
{
    public long[] TasksToHold(NewCommentForm form) => [form.TaskId, .. TextLimit.OF_POSTED_COMMENT.Store(form.Body, markdown).Value.Mentions().IdsOf(MentionKind.Task)];

    public async Task<Comment> AddAsync(NewCommentForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        Maker maker = actor.RequireMaker();
        Comment added = new() { TaskId = form.TaskId, AuthorId = maker.PersonId, AuthorKind = maker.Kind, CreatedAt = clock.GetUtcNow() };
        added.Write(TextLimit.OF_POSTED_COMMENT.Store(form.Body, markdown));
        IReadOnlyList<MentionLink> links = added.Body.Mentions();
        added.Mentions.AddRange(links.Select(link => link.ToMention()));
        db.Comments.Add(added);
        await AttachAsync(added, form, cancellationToken);
        MentioningTask mentioning = new(added.TaskId, links);
        await following.FollowMentionedPeopleAsync([mentioning], cancellationToken);
        await notices.ProduceMentionsAsync(added, cancellationToken);
        await relating.RelateMentionedTasksAsync([mentioning], cancellationToken);
        return added;
    }

    /// <summary>Puts on the comment the files its author uploaded for it and its links.</summary>
    private async Task AttachAsync(Comment comment, NewCommentForm form, CancellationToken cancellationToken)
    {
        List<long> ids = form.AttachmentIds.Distinct().ToList();
        List<Attachment> uploads = await db.Attachments
            .Where(upload => ids.Contains(upload.Id) && upload.IsDraft && upload.TaskId == comment.TaskId && upload.AddedById == comment.AuthorId)
            .ToListAsync(cancellationToken);
        if (uploads.Count != ids.Count)
            throw new RefusedException(Refusal.UnknownAttachment);

        foreach (Attachment upload in uploads)
        {
            upload.IsDraft = false;
            upload.DraftId = null;
            comment.Attachments.Add(upload);
        }

        foreach (NewLinkForm link in form.Links)
        {
            Attachment added = link.ToLink();
            added.TaskId = comment.TaskId;
            added.AddedById = actor.RequirePersonId();
            added.AddedAt = comment.CreatedAt;
            comment.Attachments.Add(added);
        }
    }
}
