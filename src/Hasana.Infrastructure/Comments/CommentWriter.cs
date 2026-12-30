using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Validation;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.People;
using Hasana.Domain.Search;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Comments;

internal sealed class CommentWriter(HasanaDbContext db, ITaskAccess tasks, INoticeProducer notices, IMentionFollowing following, IMentionRelating relating, IChangeActor actor, IMarkdownText markdown, TimeProvider clock) : ICommentWriter
{
    public async Task<WrittenComment> ReadAsync(NewCommentForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await tasks.RequireReadAsync(form.TaskId, cancellationToken);
        return new WrittenComment(form, CommentWords.Read(form.Body, markdown, cancellationToken));
    }

    public async Task<Comment> AddAsync(WrittenComment comment, CancellationToken cancellationToken)
    {
        (NewCommentForm form, CommentWords words) = comment;
        words.RequireSeen(form.HasAttachments);
        Maker maker = actor.RequireMaker();
        Comment added = new() { TaskId = form.TaskId, AuthorId = maker.PersonId, AuthorKind = maker.Kind, RuleId = actor.Rule?.RuleId, CreatedAt = clock.GetUtcNow() };
        added.Write(words.Body);
        added.Mentions.AddRange(words.Mentions.Select(link => link.ToMention()));
        db.Comments.Add(added);
        await AttachAsync(added, form, cancellationToken);
        await TakeUpMentionsAsync(added, words.Mentions, cancellationToken);
        await notices.ProduceCommentAsync(added, words.Mentions, cancellationToken);
        return added;
    }

    public CommentWords Read(EditCommentForm form, CancellationToken cancellationToken) => CommentWords.Read(form.Body, markdown, cancellationToken);

    public async Task EditAsync(Comment comment, CommentWords edited, CancellationToken cancellationToken)
    {
        edited.RequireSeen(!edited.IsSeen && await db.Attachments.AnyAsync(attachment => attachment.CommentId == comment.Id, cancellationToken));
        List<MentionLink> before = comment.Mentions.Select(mention => new MentionLink(mention.Kind, mention.TargetId)).ToList();
        List<MentionLink> added = edited.Mentions.Except(before).ToList();
        comment.Edit(edited.Body, clock.GetUtcNow());
        comment.Mentions.RemoveAll(mention => !edited.Mentions.Contains(new MentionLink(mention.Kind, mention.TargetId)));
        comment.Mentions.AddRange(added.Select(link => link.ToMention()));
        if (added.Count == 0)
            return;

        await TakeUpMentionsAsync(comment, added, cancellationToken);
        await notices.ProduceMentionsAsync(comment, added, cancellationToken);
    }

    /// <summary>Has the people <paramref name="links" /> name follow the task of <paramref name="comment" />, and relates the tasks they name.</summary>
    private async Task TakeUpMentionsAsync(Comment comment, IReadOnlyList<MentionLink> links, CancellationToken cancellationToken)
    {
        MentioningTask mentioning = new(comment.TaskId, links);
        await following.FollowMentionedPeopleAsync([mentioning], cancellationToken);
        await relating.RelateMentionedTasksAsync([mentioning], cancellationToken);
    }

    /// <summary>Puts on the comment the files its author uploaded for it and its links.</summary>
    private async Task AttachAsync(Comment comment, NewCommentForm form, CancellationToken cancellationToken)
    {
        comment.Attachments.AddRange(await db.TakeUnsentAsync(new UnsentFileHolder(comment.TaskId, comment.AuthorId), form.AttachmentIds, cancellationToken));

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
