using System.Text.Json.Serialization;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>One question or heading of a Form as it is saved.</summary>
public sealed class FormQuestionForm
{
    /// <summary>How many options a new choice question starts with.</summary>
    private const int STARTING_OPTIONS = 2;

    /// <summary>What other questions of the Form name this one by.</summary>
    public Guid Key { get; set; } = Guid.NewGuid();

    /// <summary>The id of the question changed; null for a new one.</summary>
    public long? Id { get; set; }

    public FormQuestionKind Kind { get; set; }

    /// <summary>What part of the task the answer fills.</summary>
    public FormAnswerPlace Fills { get; set; }

    [RequiredText(Refusal.MissingQuestionLabel, FormQuestion.MAX_LABEL_LENGTH)]
    public string Label { get; set; } = string.Empty;

    /// <summary>The plain text under the question; empty for none.</summary>
    [MaxTextLength(Refusal.QuestionHelpTooLong, FormQuestion.MAX_HELP_LENGTH)]
    public string HelpText { get; set; } = string.Empty;

    public bool IsRequired { get; set; }

    /// <summary>The options of a choice or yes or no question, in the order they are offered.</summary>
    [NotEmpty(Refusal.InvalidFormOptions, When = nameof(HasWordedOptions))]
    [ValidDisplayNames(Refusal.InvalidFormOptions, When = nameof(HasWordedOptions))]
    [DistinctNames(Refusal.InvalidFormOptions, When = nameof(HasWordedOptions))]
    [MaxCount(Refusal.TooManyFormOptions, FormQuestion.MAX_OPTIONS)]
    public IReadOnlyList<FormOptionForm> Options { get; set; } = [];

    /// <summary>The smallest number the answer may be; null for any.</summary>
    public decimal? MinNumber { get; set; }

    /// <summary>The largest number the answer may be; null for any.</summary>
    [LeftOut(Refusal.InvalidNumberLimits, Unless = nameof(HasPossibleNumberLimits))]
    public decimal? MaxNumber { get; set; }

    /// <summary>Whether the answer may be a whole number only.</summary>
    public bool IsWholeNumber { get; set; }

    /// <summary>The most characters of a text answer; null for as many as its kind has room for.</summary>
    [LeftOut(Refusal.InvalidCharacterLimit, Unless = nameof(IsCharacterLimitPossible))]
    public int? MaxCharacters { get; set; }

    /// <summary>The key of the earlier choice or yes or no question this one shows only for some answers to; null when it always shows.</summary>
    public Guid? DependsOn { get; set; }

    /// <summary>The keys of the options of that question that show this one when any is picked.</summary>
    [NotEmpty(Refusal.MissingCondition, When = nameof(IsDependent))]
    public IReadOnlyList<Guid> ShownFor { get; set; } = [];

    [JsonIgnore]
    public bool IsDependent => DependsOn is not null;

    [JsonIgnore]
    public bool HasWordedOptions => Kind.HasWordedOptions();

    [JsonIgnore]
    public bool HasPossibleNumberLimits => Limits.HasRoomForNumbers;

    [JsonIgnore]
    public bool IsCharacterLimitPossible => (Limits with { MinNumber = null, MaxNumber = null, IsWholeNumber = false }).Fit(Kind);

    private FormAnswerLimits Limits => new(MinNumber, MaxNumber, IsWholeNumber, MaxCharacters);

    /// <summary>A new question of <paramref name="kind" />, without words.</summary>
    public static FormQuestionForm New(FormQuestionKind kind)
    {
        FormQuestionForm question = new();
        question.TurnInto(kind);
        return question;
    }

    /// <summary>The questions <paramref name="questions" />, to be changed.</summary>
    public static List<FormQuestionForm> ListOf(IReadOnlyList<FormQuestionView> questions)
    {
        List<FormQuestionForm> listed = questions.Select(From).ToList();
        foreach ((FormQuestionForm question, FormQuestionView view) in listed.Zip(questions).Where(pair => pair.Second.ShownFor.Count > 0))
        {
            FormQuestionForm earlier = listed.First(other => other.Options.Any(option => option.Id == view.ShownFor[0]));
            question.DependsOn = earlier.Key;
            question.ShownFor = earlier.Options.Where(option => view.ShownFor.Contains(option.Id!.Value)).Select(option => option.Key).ToList();
        }

        return listed;
    }

    /// <summary>What the question asks for and when, apart from its words.</summary>
    public FormQuestionShape ToShape() => new(Kind, Fills, IsRequired) { Limits = Limits, Options = Options.Select(option => option.ToShape()).ToList(), ShownFor = ShownFor };

    /// <summary>Makes the question one of <paramref name="kind" />, keeping of its limits, options and Required what that kind has.</summary>
    public void TurnInto(FormQuestionKind kind)
    {
        if (kind == FormQuestionKind.YesNo)
            Options = [FormOptionForm.New(isYes: true), FormOptionForm.New(isYes: false)];
        else if (!kind.HasOptions())
            Options = [];
        else if (!HasWordedOptions)
            Options = Enumerable.Range(0, STARTING_OPTIONS).Select(_ => FormOptionForm.New()).ToList();

        if (kind != FormQuestionKind.Number)
            (MinNumber, MaxNumber, IsWholeNumber) = (null, null, false);

        IsRequired &= kind != FormQuestionKind.Heading;
        Fills = kind == FormQuestionKind.Files ? FormAnswerPlace.Attachments : FormAnswerPlace.Description;
        Kind = kind;
        if (!IsCharacterLimitPossible)
            MaxCharacters = null;
    }

    /// <summary>Takes the ids the question and its options have once saved.</summary>
    public void Take(SavedFormQuestion saved)
    {
        Id = saved.Id;
        Options = Options.Select(option => option with { Id = saved.OptionIds.TryGetValue(option.Key, out long id) ? id : option.Id }).ToList();
    }

    private static FormQuestionForm From(FormQuestionView question) => new()
    {
        Id = question.Id,
        Kind = question.Kind,
        Fills = question.Fills,
        Label = question.Label,
        HelpText = question.HelpText,
        IsRequired = question.IsRequired,
        Options = question.Options.Select(FormOptionForm.From).ToList(),
        MinNumber = question.Limits.MinNumber,
        MaxNumber = question.Limits.MaxNumber,
        IsWholeNumber = question.Limits.IsWholeNumber,
        MaxCharacters = question.Limits.MaxCharacters,
    };
}
