using Hasana.Application.Extensions;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Extensions;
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

    /// <summary>The answer the question shows for only some options of; null when it always shows.</summary>
    public QuestionAnswer? Earlier { get; init; }

    /// <summary>The Requested date of the task the Form is filled in on, which may be past; null for none and for any other question.</summary>
    public DateOnly? TaskDate { get; init; }

    /// <summary>Whether the answer is the date the task has, or none for a task without one, rather than one the sender gave.</summary>
    public bool IsTaskDate => Date == TaskDate;

    /// <summary>Whether the task answers the question for good, which is then shown and not asked.</summary>
    public bool IsSettled { get; init; }

    /// <summary>The answer to the question asked before this one; null for the first.</summary>
    public QuestionAnswer? Previous { get; init; }

    /// <summary>The answer to a short text question.</summary>
    [NotBlank(Refusal.MissingAnswer, When = nameof(IsLineNeeded))]
    [MaxTextLength(Refusal.AnswerTooLong, MAX_LINE_LENGTH)]
    [LeftOut(Refusal.AnswerTooLong, When = nameof(IsOverCharacterLimit))]
    public string Line { get; set; } = string.Empty;

    /// <summary>The Rich text answering a long text question.</summary>
    [NotBlank(Refusal.MissingAnswer, When = nameof(IsTextNeeded))]
    [MaxTextLength(Refusal.AnswerTooLong, TaskItem.MAX_DESCRIPTION_LENGTH)]
    [LeftOut(Refusal.AnswerTooLong, When = nameof(IsOverCharacterLimit))]
    public string Text { get; set; } = string.Empty;

    [Chosen(Refusal.MissingAnswer, When = nameof(IsNumberNeeded))]
    [LeftOut(Refusal.AnswerOutOfRange, When = nameof(IsOutOfRange))]
    [LeftOut(Refusal.AnswerNotWhole, When = nameof(IsFractionRefused))]
    public decimal? Number { get; set; }

    /// <summary>The ids of the options picked.</summary>
    [NotEmpty(Refusal.MissingAnswer, When = nameof(IsPickNeeded))]
    public IReadOnlyList<long> Picked { get; set; } = [];

    [Chosen(Refusal.MissingAnswer, When = nameof(IsDateNeeded))]
    [LeftOut(Refusal.RequestedDateInPast, When = nameof(IsRequestedInPast))]
    public DateOnly? Date { get; set; }

    /// <summary>The answer to a duration question, in seconds that make whole minutes.</summary>
    [Chosen(Refusal.MissingAnswer, When = nameof(IsDurationNeeded))]
    public int? Seconds { get; set; }

    /// <summary>The files and links that answer a question for files.</summary>
    [LeftOut(Refusal.FilesStillUploading, When = nameof(IsUploading))]
    [NotEmpty(Refusal.MissingAnswer, When = nameof(IsFileNeeded))]
    [MaxCount(Refusal.TooManyAnswerFiles, FormQuestion.MAX_FILES)]
    [LeftOut(Refusal.TooManyOutsideFiles, When = nameof(IsOverOutsideFiles))]
    [LeftOut(Refusal.InvalidLink, When = nameof(HasWrongFile))]
    public IReadOnlyList<AnswerFile> Files { get; set; } = [];

    /// <summary>Whether files for the answer are on their way.</summary>
    public bool IsUploading { get; set; }

    /// <summary>The name of the property that holds the answer; a heading's is that of a line, which stays empty.</summary>
    public string FieldName => Question.Kind switch
    {
        FormQuestionKind.ShortText or FormQuestionKind.Heading => nameof(Line),
        FormQuestionKind.LongText => nameof(Text),
        FormQuestionKind.Number => nameof(Number),
        _ when Question.Kind.HasOptions() => nameof(Picked),
        FormQuestionKind.Date => nameof(Date),
        FormQuestionKind.Duration => nameof(Seconds),
        FormQuestionKind.Files => nameof(Files),
        _ => throw new ArgumentOutOfRangeException(nameof(Question), Question.Kind, null),
    };

    /// <summary>Whether the question is asked, given the answers before it.</summary>
    public bool IsShown => Question.ShownFor.Count == 0 || (Earlier is { IsShown: true } earlier && earlier.Picked.Any(Question.ShownFor.Contains));

    public bool IsLineNeeded => IsNeeded(FormQuestionKind.ShortText);

    public bool IsTextNeeded => IsNeeded(FormQuestionKind.LongText);

    public bool IsNumberNeeded => IsNeeded(FormQuestionKind.Number);

    public bool IsPickNeeded => Question.IsRequired && Question.Kind.HasOptions();

    public bool IsDateNeeded => !IsSettled && IsNeeded(FormQuestionKind.Date);

    public bool IsDurationNeeded => IsNeeded(FormQuestionKind.Duration);

    public bool IsFileNeeded => IsNeeded(FormQuestionKind.Files);

    /// <summary>Whether a reader sees more characters in the text than the question's own limit; false for a text too long for any question.</summary>
    public bool IsOverCharacterLimit => Text.Length <= TaskItem.MAX_DESCRIPTION_LENGTH && Question.Limits.MaxCharacters is { } most && Math.Max(Line.Length, Text.VisibleLength()) > most;

    /// <summary>Whether the number is under the question's smallest or over its largest.</summary>
    public bool IsOutOfRange => Number is { } number && !Question.Limits.Hold(number);

    /// <summary>Whether the number has a fraction where only a whole number will do.</summary>
    public bool IsFractionRefused => Question.Limits.IsWholeNumber && Number is { } number && !decimal.IsInteger(number);

    /// <summary>Whether the date asks for the task before today, and is not the one the task has.</summary>
    public bool IsRequestedInPast => Question.Fills == FormAnswerPlace.RequestedDate && Date < today && Date != TaskDate;

    /// <summary>Whether one of the files is neither an uploaded file nor a link that can be attached.</summary>
    public bool HasWrongFile => Files.Any(file => !file.IsValid);

    /// <summary>Whether the files someone without an account uploaded for the question and those before it are more than one Outside request takes.</summary>
    public bool IsOverOutsideFiles => OutsideFiles > 0 && UpToHere().Sum(answer => answer.OutsideFiles) > OutsideSending.MAX_FILES;

    /// <summary>The options picked, in the order they are offered.</summary>
    public IEnumerable<FormOptionView> PickedOptions => Question.Options.Where(option => Picked.Contains(option.Id));

    /// <summary>Whether the question is asked and answered.</summary>
    public bool IsGiven => IsShown && !IsSettled && IsFilled;

    /// <summary>Whether there is an answer, to a question that shows or not.</summary>
    public bool IsFilled => Question.Kind switch
    {
        FormQuestionKind.ShortText => !string.IsNullOrWhiteSpace(Line),
        FormQuestionKind.LongText => !string.IsNullOrWhiteSpace(Text),
        FormQuestionKind.Number => Number is not null,
        _ when Question.Kind.HasOptions() => Picked.Count > 0,
        FormQuestionKind.Date => Date is not null,
        FormQuestionKind.Duration => Seconds is not null,
        FormQuestionKind.Files => Files.Count > 0,
        FormQuestionKind.Heading => false,
        _ => throw new ArgumentOutOfRangeException(nameof(Question), Question.Kind, null),
    };

    /// <summary>How many files someone without an account uploaded for the question, none while it does not show.</summary>
    private int OutsideFiles => IsShown ? Files.Count(file => file.Seal is not null) : 0;

    /// <summary>Takes the answer sent; false, taking nothing, when it holds a part the question's kind does not or a duration not in whole minutes, or picks an option the question does not have or more than it takes.</summary>
    public bool Take(SubmittedAnswer answer)
    {
        FormQuestionKind kind = Question.Kind;
        List<long> picked = answer.OptionIds?.Distinct().ToList() ?? [];
        bool isOfKind = (answer.Text is null || kind.TextRoom() > 0)
                        && (answer.Number is null || kind == FormQuestionKind.Number)
                        && (answer.Date is null || kind == FormQuestionKind.Date)
                        && (answer.Seconds is not { } seconds || (kind == FormQuestionKind.Duration && Duration.IsValid(seconds)))
                        && (answer.OptionIds is null || kind.HasOptions())
                        && (answer.Files is null || kind == FormQuestionKind.Files);
        if (!isOfKind || !picked.All(IsOffered) || (picked.Count > 1 && kind != FormQuestionKind.MultipleChoice))
            return false;

        if (kind == FormQuestionKind.LongText)
            Text = answer.Text ?? string.Empty;
        else
            Line = answer.Text ?? string.Empty;

        Number = answer.Number;
        Date = answer.Date;
        Seconds = answer.Seconds;
        Picked = picked;
        Files = answer.Files ?? [];
        return true;
    }

    /// <summary>Takes the answer <paramref name="kept" />, less the options the question no longer has.</summary>
    public void Restore(SubmittedAnswer kept) => Take(kept.WithOptions(kept.OptionIds?.Where(IsOffered).ToList()));

    /// <summary>Takes over the answer <paramref name="earlier" /> to the same question as it was, less options it no longer has and a date that was the task's.</summary>
    public void Keep(QuestionAnswer earlier)
    {
        if (IsSettled)
            return;

        (Line, Text, Number, Seconds) = (earlier.Line, earlier.Text, earlier.Number, earlier.Seconds);
        (Date, Files, Picked) = (earlier.IsTaskDate ? TaskDate : earlier.Date, earlier.Files, earlier.Picked.Where(IsOffered).ToList());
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
        Seconds = Seconds,
        OptionIds = Question.Kind.HasOptions() ? Picked.ToList() : null,
        Files = Question.Kind == FormQuestionKind.Files ? Files.ToList() : null,
    };

    /// <summary>The answer and those before it.</summary>
    private IEnumerable<QuestionAnswer> UpToHere()
    {
        for (QuestionAnswer? answer = this; answer is not null; answer = answer.Previous)
            yield return answer;
    }

    private bool IsNeeded(FormQuestionKind kind) => Question.IsRequired && Question.Kind == kind;

    private bool IsOffered(long optionId) => Question.Options.Any(option => option.Id == optionId);
}
