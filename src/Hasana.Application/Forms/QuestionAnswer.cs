using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Forms;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Forms;

/// <summary>The answer to one question of a Form, only the part of the question's kind used; a heading takes none.</summary>
public sealed class QuestionAnswer(FormQuestionView question, DateOnly today)
{
    /// <summary>The room for the answer to a short text question.</summary>
    public const int MAX_LINE_LENGTH = TaskItem.MAX_NAME_LENGTH;

    /// <summary>The question answered.</summary>
    public FormQuestionView Question { get; } = question;

    /// <summary>The answer to a short text question.</summary>
    [NotBlank(Refusal.MissingAnswer, When = nameof(IsLineNeeded))]
    [MaxTextLength(Refusal.AnswerTooLong, MAX_LINE_LENGTH)]
    public string Line { get; set; } = string.Empty;

    /// <summary>The Rich text answering a long text question.</summary>
    [NotBlank(Refusal.MissingAnswer, When = nameof(IsTextNeeded))]
    [MaxTextLength(Refusal.AnswerTooLong, TaskItem.MAX_DESCRIPTION_LENGTH)]
    public string Text { get; set; } = string.Empty;

    [Chosen(Refusal.MissingAnswer, When = nameof(IsNumberNeeded))]
    public decimal? Number { get; set; }

    [Chosen(Refusal.MissingAnswer, When = nameof(IsDateNeeded))]
    [LeftOut(Refusal.RequestedDateInPast, When = nameof(IsRequestedInPast))]
    public DateOnly? Date { get; set; }

    /// <summary>The name of the property that holds the answer; a heading's is that of a line, which stays empty.</summary>
    public string FieldName => Question.Kind switch
    {
        FormQuestionKind.ShortText or FormQuestionKind.Heading => nameof(Line),
        FormQuestionKind.LongText => nameof(Text),
        FormQuestionKind.Number => nameof(Number),
        FormQuestionKind.Date => nameof(Date),
        _ => throw new ArgumentOutOfRangeException(nameof(Question), Question.Kind, null),
    };

    public bool IsLineNeeded => IsNeeded(FormQuestionKind.ShortText);

    public bool IsTextNeeded => IsNeeded(FormQuestionKind.LongText);

    public bool IsNumberNeeded => IsNeeded(FormQuestionKind.Number);

    public bool IsDateNeeded => IsNeeded(FormQuestionKind.Date);

    /// <summary>Whether the date asks for the task before today.</summary>
    public bool IsRequestedInPast => Question.Fills == FormAnswerPlace.RequestedDate && Date < today;

    /// <summary>Whether the question is answered.</summary>
    public bool IsGiven => Question.Kind switch
    {
        FormQuestionKind.ShortText => !string.IsNullOrWhiteSpace(Line),
        FormQuestionKind.LongText => !string.IsNullOrWhiteSpace(Text),
        FormQuestionKind.Number => Number is not null,
        FormQuestionKind.Date => Date is not null,
        FormQuestionKind.Heading => false,
        _ => throw new ArgumentOutOfRangeException(nameof(Question), Question.Kind, null),
    };

    /// <summary>Takes the answer sent; false, taking nothing, when it holds a part the question's kind does not.</summary>
    public bool Take(SubmittedAnswer answer)
    {
        bool isText = Question.Kind is FormQuestionKind.ShortText or FormQuestionKind.LongText;
        if ((answer.Text is not null && !isText) || (answer.Number is not null && Question.Kind != FormQuestionKind.Number) || (answer.Date is not null && Question.Kind != FormQuestionKind.Date))
            return false;

        if (Question.Kind == FormQuestionKind.LongText)
            Text = answer.Text ?? string.Empty;
        else
            Line = answer.Text ?? string.Empty;

        Number = answer.Number;
        Date = answer.Date;
        return true;
    }

    /// <summary>The answer, to be sent.</summary>
    public SubmittedAnswer ToSubmitted() => new()
    {
        QuestionId = Question.Id,
        Text = Question.Kind switch
        {
            FormQuestionKind.ShortText => Line,
            FormQuestionKind.LongText => Text,
            _ => null,
        },
        Number = Number,
        Date = Date,
    };

    private bool IsNeeded(FormQuestionKind kind) => Question.IsRequired && Question.Kind == kind;
}
