using Hasana.Application.Refusals;
using Hasana.Domain.Comments;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Validation;

/// <summary>How many items a kind of list may hold, and the refusal when it grows past that; a list that is longer already may stay as long as it is.</summary>
public readonly record struct ListLimit(int MaxCount, Refusal TooMany)
{
    public static readonly ListLimit OF_COMMENT_ATTACHMENTS = new(Comment.MAX_ATTACHMENTS, Refusal.TooManyCommentAttachments);

    public static readonly ListLimit OF_PROJECT_FIELDS = new(CustomField.MAX_PER_PROJECT, Refusal.TooManyCustomFields);

    public static readonly ListLimit OF_TEMPLATE_FIELDS = new(CustomField.MAX_PER_PROJECT, Refusal.TooManyTemplateFields);

    public static readonly ListLimit OF_FIELD_OPTIONS = new(CustomField.MAX_OPTIONS, Refusal.TooManyFieldOptions);

    /// <summary>Whether a list of <paramref name="count" /> items takes no more.</summary>
    public bool IsReachedBy(int count) => count >= MaxCount;

    /// <summary>How many more items a list of <paramref name="count" /> takes.</summary>
    public int RoomAfter(int count) => Math.Max(MaxCount - count, 0);

    /// <summary>Refuses with <see cref="TooMany" /> when a list of <paramref name="before" /> items that gets <paramref name="after" /> grows past the limit.</summary>
    public void RequireRoom(int before, int after)
    {
        if (after > MaxCount && after > before)
            throw new RefusedException(TooMany);
    }
}
