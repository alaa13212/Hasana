using Hasana.Application.Refusals;
using Hasana.Domain.Comments;
using Hasana.Domain.Forms;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.RichText;

/// <summary>How long a kind of rich text may be as stored, and the refusal when it is longer.</summary>
internal readonly record struct TextLimit(int MaxLength, Refusal TooLong)
{
    public static readonly TextLimit OF_COMMENT = new(Comment.MAX_BODY_LENGTH, Refusal.CommentTooLong);
    public static readonly TextLimit OF_POSTED_COMMENT = OF_COMMENT with { IsTrimmed = true };
    public static readonly TextLimit OF_DESCRIPTION = new(TaskItem.MAX_DESCRIPTION_LENGTH, Refusal.DescriptionTooLong);

    public static readonly TextLimit OF_STATUS_UPDATE_TEXT = new(TaskItem.MAX_DESCRIPTION_LENGTH, Refusal.StatusUpdateTextTooLong) { IsTrimmed = true };

    public static readonly TextLimit OF_RECORDED_DECISION_WHY = new(TaskItem.MAX_DESCRIPTION_LENGTH, Refusal.RecordedDecisionWhyTooLong) { IsTrimmed = true };

    public static readonly TextLimit OF_FORM_INTRODUCTION = new(Form.MAX_INTRODUCTION_LENGTH, Refusal.FormIntroductionTooLong) { IsTrimmed = true };

    public static readonly TextLimit OF_FORM_ANSWERS = new(TaskItem.MAX_DESCRIPTION_LENGTH, Refusal.AnswersTooLong);

    /// <summary>Whether white space around the text is left out.</summary>
    public bool IsTrimmed { get; init; }

    /// <summary>
    ///     What is stored of <paramref name="typed" />; refuses with <see cref="TooLong" /> when that is too long, or when
    ///     <paramref name="typed" /> is longer than any text with names in its mentions.
    /// </summary>
    public StoredText Store(string typed, IMarkdownText markdown)
    {
        if (typed.Length > MaxLength * MentionLink.TYPED_LENGTH_FACTOR)
            throw new RefusedException(TooLong);

        StoredText stored = StoredText.Of(typed, markdown);
        if (IsTrimmed)
            stored = stored.Trim();

        return stored.Value.Length <= MaxLength ? stored : throw new RefusedException(TooLong);
    }
}
