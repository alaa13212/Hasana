using System.Text.Json.Serialization;
using Hasana.Application.Attachments;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Comments;

namespace Hasana.Application.Comments;

/// <summary>What adding a comment asks: the task, the comment as Markdown, the files uploaded for it and its links.</summary>
public sealed class NewCommentForm : ICompositeForm
{
    public long TaskId { get; set; }

    [NotBlank(Refusal.MissingComment, Unless = nameof(HasAttachments))]
    [MaxTextLength(Refusal.CommentTooLong, Comment.MAX_TYPED_BODY_LENGTH)]
    public string Body { get; set; } = string.Empty;

    /// <summary>The ids of the files the caller uploaded for this comment.</summary>
    public List<long> AttachmentIds { get; set; } = new();

    /// <summary>The links to attach; the place of each is this comment, whatever it says.</summary>
    public List<NewLinkForm> Links { get; set; } = new();

    /// <summary>Whether the comment brings files or links, which may stand without words.</summary>
    [JsonIgnore]
    public bool HasAttachments => AttachmentCount > 0;

    /// <summary>How many files and links the comment brings.</summary>
    [JsonIgnore]
    [CountUpTo(Refusal.TooManyCommentAttachments, Comment.MAX_ATTACHMENTS)]
    public int AttachmentCount => AttachmentIds.Count + Links.Count;

    [JsonIgnore]
    public IEnumerable<object> Parts => Links;
}
