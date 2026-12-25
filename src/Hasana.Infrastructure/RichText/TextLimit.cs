using Hasana.Application.Extensions;
using Hasana.Application.Refusals;
using Hasana.Domain.Comments;
using Hasana.Domain.Forms;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.RichText;

/// <summary>How long a kind of rich text may be as stored, and the refusal when it is longer.</summary>
internal readonly record struct TextLimit(int MaxLength, Refusal TooLong)
{
    /// <summary>How many times its stored length a text may be as sent, its names left out, such as a checklist of short items.</summary>
    private const int SENT_LENGTH_FACTOR = 2;

    public static readonly TextLimit OF_COMMENT = new(Comment.MAX_BODY_LENGTH, Refusal.CommentTooLong);
    public static readonly TextLimit OF_POSTED_COMMENT = OF_COMMENT with { IsTrimmed = true };
    public static readonly TextLimit OF_DESCRIPTION = new(TaskItem.MAX_DESCRIPTION_LENGTH, Refusal.DescriptionTooLong);

    public static readonly TextLimit OF_PRIVATE_NOTE = OF_DESCRIPTION with { TooLong = Refusal.PrivateNoteTextTooLong };

    public static readonly TextLimit OF_STATUS_UPDATE_TEXT = new(TaskItem.MAX_DESCRIPTION_LENGTH, Refusal.StatusUpdateTextTooLong) { IsTrimmed = true };

    public static readonly TextLimit OF_RECORDED_DECISION_WHY = new(TaskItem.MAX_DESCRIPTION_LENGTH, Refusal.RecordedDecisionWhyTooLong) { IsTrimmed = true };

    public static readonly TextLimit OF_FORM_INTRODUCTION = new(Form.MAX_INTRODUCTION_LENGTH, Refusal.FormIntroductionTooLong) { IsTrimmed = true };

    public static readonly TextLimit OF_RULE_COMMENT = new(RuleEffect.MAX_COMMENT_LENGTH, Refusal.RuleCommentTooLong) { IsTrimmed = true };

    public static readonly TextLimit OF_FORM_ANSWERS = new(TaskItem.MAX_DESCRIPTION_LENGTH, Refusal.AnswersTooLong);

    public static readonly TextLimit OF_FORM_ANSWERS_BELOW = OF_FORM_ANSWERS with { TooLong = Refusal.NoRoomForAnswers };

    public static readonly TextLimit OF_VERDICT_COMMENT = new(ReviewVerdict.MAX_COMMENT_LENGTH, Refusal.VerdictCommentTooLong) { IsTrimmed = true };

    public static readonly TextLimit OF_DECISION_CONTEXT = new(DecisionRound.MAX_CONTEXT_LENGTH, Refusal.DecisionContextTooLong) { IsTrimmed = true };

    public static readonly TextLimit OF_DECISION_ANSWER = new(DecisionRound.MAX_ANSWER_LENGTH, Refusal.DecisionCommentTooLong) { IsTrimmed = true };

    /// <summary>Whether white space around the text is left out.</summary>
    public bool IsTrimmed { get; init; }

    /// <summary>Refuses with <see cref="TooLong" /> when those of <paramref name="parts" /> that would each fit are far longer together than a text that does.</summary>
    public void RequireNotTooLongTogether(IEnumerable<string> parts)
    {
        int most = MaxLength;
        if (parts.Where(part => part.Length <= most).Sum(part => (long)part.Length) > (long)most * SENT_LENGTH_FACTOR)
            throw new RefusedException(TooLong);
    }

    /// <summary>
    ///     What is stored of <paramref name="typed" />; refuses with <see cref="TooLong" /> when that is too long, or as
    ///     <see cref="Read" /> does.
    /// </summary>
    public StoredText Store(string typed, IMarkdownText markdown, CancellationToken cancellationToken)
    {
        StoredText stored = Read(typed, markdown, cancellationToken);
        if (IsTrimmed)
            stored = stored.Trim();

        return RequireFitting(stored);
    }

    /// <summary><paramref name="stored" />; refuses with <see cref="TooLong" /> when it is too long.</summary>
    public StoredText RequireFitting(StoredText stored) => stored.Value.Length <= MaxLength ? stored : throw new RefusedException(TooLong);

    /// <summary>
    ///     What is stored of <paramref name="typed" /> with the white space around it, however long; refuses with <see cref="TooLong" />, without reading it, when
    ///     <paramref name="typed" /> is far longer than a text that fits, whatever names its Mentions hold.
    /// </summary>
    public StoredText Read(string typed, IMarkdownText markdown, CancellationToken cancellationToken)
    {
        if (typed.Length > MaxLength * MentionLink.TYPED_LENGTH_FACTOR || (typed.Length > MaxLength * SENT_LENGTH_FACTOR && typed.LengthWithoutNames() > MaxLength * SENT_LENGTH_FACTOR))
            throw new RefusedException(TooLong);

        return StoredText.Of(typed, markdown, cancellationToken);
    }
}
