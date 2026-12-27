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

internal sealed class CommentWriter(HasanaDbContext db, ITaskAccess tasks, INoticeProducer notices, IMentionFollowing following, IMentionRelating relating, IChangeActor actor, IMarkdownText markdown, TimeProvider clock) : ICommentWriter
{
    public async Task<WrittenComment> ReadAsync(NewCommentForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await tasks.RequireReadAsync(form.TaskId, cancellationToken);
        StoredText body = TextLimit.OF_POSTED_COMMENT.Store(form.Body, markdown, cancellationToken);
        return new WrittenComment(form, body, body.Value.Mentions(cancellationToken));
    }

    public async Task<Comment> AddAsync(WrittenComment comment, CancellationToken cancellationToken)
    {
        (NewCommentForm form, StoredText body, IReadOnlyList<MentionLink> links) = comment;
        Maker maker = actor.RequireMaker();
        Comment added = new() { TaskId = form.TaskId, AuthorId = maker.PersonId, AuthorKind = maker.Kind, RuleId = actor.Rule?.RuleId, CreatedAt = clock.GetUtcNow() };
        added.Write(body);
        added.Mentions.AddRange(links.Select(link => link.ToMention()));
        db.Comments.Add(added);
        await AttachAsync(added, form, cancellationToken);
        await TakeUpMentionsAsync(added, links, cancellationToken);
        return added;
    }

    public EditedComment Read(EditCommentForm form, CancellationToken cancellationToken)
    {
        StoredText body = TextLimit.OF_POSTED_COMMENT.Store(form.Body, markdown, cancellationToken);
        return new EditedComment(body, body.Value.Mentions(cancellationToken));
    }

    public async Task EditAsync(Comment comment, EditedComment edited, CancellationToken cancellationToken)
    {
        List<MentionLink> before = comment.Mentions.Select(mention => new MentionLink(mention.Kind, mention.TargetId)).ToList();
        List<MentionLink> added = edited.Mentions.Except(before).ToList();
        comment.Edit(edited.Body, clock.GetUtcNow());
        comment.Mentions.RemoveAll(mention => !edited.Mentions.Contains(new MentionLink(mention.Kind, mention.TargetId)));
        comment.Mentions.AddRange(added.Select(link => link.ToMention()));
        if (added.Count > 0)
            await TakeUpMentionsAsync(comment, added, cancellationToken);
    }

    /// <summary>Has the people <paramref name="links" /> name follow the task of <paramref name="comment" /> and hear of it, and relates the tasks they name.</summary>
    private async Task TakeUpMentionsAsync(Comment comment, IReadOnlyList<MentionLink> links, CancellationToken cancellationToken)
    {
        MentioningTask mentioning = new(comment.TaskId, links);
        await following.FollowMentionedPeopleAsync([mentioning], cancellationToken);
        await notices.ProduceMentionsAsync(comment, links, cancellationToken);
        await relating.RelateMentionedTasksAsync([mentioning], cancellationToken);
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
