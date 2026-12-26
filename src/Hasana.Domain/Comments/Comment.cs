using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Attachments;
using Hasana.Domain.Deletion;
using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Comments;

/// <summary>A comment on a task, written as Rich text, which its author, or for a Rule's whoever works on the projects of its team, can delete and restore and a workspace admin can restore.</summary>
[Index(nameof(TaskId), nameof(CreatedAt))]
public sealed class Comment : DeletableBase, IWrittenComment, ITaskScoped, ISearchable
{
    public const int MAX_BODY_LENGTH = 20_000;

    /// <summary>The longest comment as a person sends it, with the names in its mentions.</summary>
    public const int MAX_TYPED_BODY_LENGTH = MAX_BODY_LENGTH * MentionLink.TYPED_LENGTH_FACTOR;

    public long Id { get; set; }

    public long TaskId { get; set; }

    /// <summary>The id of the person who wrote it, or whose agent did; null when no person wrote it, or Asana did not name who did.</summary>
    public long? AuthorId { get; set; }

    public ActorKind AuthorKind { get; set; }

    /// <summary>The id of the Rule that added it; null when none did.</summary>
    public long? RuleId { get; set; }

    /// <summary>The comment as Markdown, kept as written but for the names in its mentions, the boxes of its checklists and unknown picture sizes.</summary>
    [StringLength(MAX_BODY_LENGTH)] public string Body { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When its author last changed its words; null when they never did.</summary>
    public DateTimeOffset? EditedAt { get; private set; }

    /// <summary>The folded text of the row that search looks in.</summary>
    public string SearchText { get; set; } = string.Empty;

    public TaskItem Task { get; set; } = null!;

    public Person? Author { get; set; }

    [DeleteBehavior(DeleteBehavior.SetNull)]
    public Rule? Rule { get; set; }

    public List<Mention> Mentions { get; set; } = [];

    public List<Attachment> Attachments { get; set; } = [];

    public void Write(StoredText body) => Body = body.Value;

    /// <summary>Puts <paramref name="body" /> in place of what it said, at <paramref name="now" />; nothing when it says the same.</summary>
    public void Edit(StoredText body, DateTimeOffset now)
    {
        if (body.Value == Body)
            return;

        Write(body);
        EditedAt = now;
    }

    /// <summary>Folds the body into <see cref="SearchText" />.</summary>
    public void UpdateSearchText(IMarkdownText markdown) => SearchText = SearchFolding.Index(markdown.TextOf(Body));
}
