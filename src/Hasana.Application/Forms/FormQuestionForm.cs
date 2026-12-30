using System.Text.Json.Serialization;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Hasana.Domain.Tasks;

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

    /// <summary>The id of the Custom field the answer fills; null for none.</summary>
    public long? CustomFieldId { get; set; }

    [RequiredText(Refusal.MissingQuestionLabel, FormQuestion.MAX_LABEL_LENGTH)]
    public string Label { get; set; } = string.Empty;

    /// <summary>The plain text under the question; empty for none.</summary>
    [MaxTextLength(Refusal.QuestionHelpTooLong, FormQuestion.MAX_HELP_LENGTH)]
    public string HelpText { get; set; } = string.Empty;

    public bool IsRequired { get; set; }

    /// <summary>Whether the option picked says which section the task goes in.</summary>
    public bool IsSectionPicker { get; set; }

    /// <summary>The options of a choice or yes or no question, in the order they are offered.</summary>
    [NotEmpty(Refusal.InvalidFormOptions, When = nameof(HasWordedOptions))]
    [ValidDisplayNames(Refusal.InvalidFormOptions, When = nameof(HasOwnOptions))]
    [DistinctNames(Refusal.InvalidFormOptions, When = nameof(HasOwnOptions))]
    [MaxCount(Refusal.TooManyFormOptions, FormQuestion.MAX_OPTIONS, When = nameof(HasOwnOptions))]
    [LeftOut(Refusal.MissingFieldOption, When = nameof(IsFieldOptionMissing))]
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

    /// <summary>Whether the question picks the section and an option of it lost the one it named.</summary>
    [JsonIgnore]
    public bool IsSectionLost => IsSectionPicker && Options.Any(option => option.HasLostSection);

    [JsonIgnore]
    public bool IsDependent => DependsOn is not null;

    [JsonIgnore]
    public bool HasWordedOptions => Kind.HasWordedOptions();

    /// <summary>Whether the editor of the Form writes the options, rather than a Dropdown field giving them.</summary>
    [JsonIgnore]
    public bool HasOwnOptions => HasWordedOptions && Fills != FormAnswerPlace.CustomField;

    /// <summary>Whether yes or no names no option of the Dropdown field the question fills.</summary>
    [JsonIgnore]
    public bool IsFieldOptionMissing => Kind == FormQuestionKind.YesNo && Fills == FormAnswerPlace.CustomField && Options.Any(option => option.FieldOptionId is null);

    /// <summary>What the question is linked to.</summary>
    [JsonIgnore]
    public FormAnswerLink Link => new(Fills, CustomFieldId);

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

    /// <summary>A question that asks for the value of <paramref name="field" />, under its name.</summary>
    public static FormQuestionForm For(CustomFieldSummary field)
    {
        FormQuestionForm question = New(field.Kind switch
        {
            CustomFieldKind.Text => FormQuestionKind.ShortText,
            CustomFieldKind.Number => FormQuestionKind.Number,
            CustomFieldKind.Date => FormQuestionKind.Date,
            CustomFieldKind.Duration => FormQuestionKind.Duration,
            CustomFieldKind.Dropdown => FormQuestionKind.SingleChoice,
            _ => throw new ArgumentOutOfRangeException(nameof(field), field.Kind, null),
        });
        question.Label = field.Name;
        question.Fill(field);
        return question;
    }

    /// <summary>A question that offers <paramref name="tags" />, each picked one going on the task.</summary>
    public static FormQuestionForm For(IEnumerable<FormTag> tags)
    {
        FormQuestionForm question = New(FormQuestionKind.MultipleChoice);
        question.Options = tags.Take(FormQuestion.MAX_OPTIONS).Select(tag => FormOptionForm.New() with { Name = tag.Name, TagId = tag.Id }).ToList();
        return question;
    }

    /// <summary>A question that asks for the name of the task with <paramref name="words" />.</summary>
    public static FormQuestionForm ForName(string words) => new() { Kind = FormQuestionKind.ShortText, Fills = FormAnswerPlace.Name, Label = words, IsRequired = true };

    /// <summary>A question that asks for the Requested date with <paramref name="words" />.</summary>
    public static FormQuestionForm ForRequestedDate(string words) => new() { Kind = FormQuestionKind.Date, Fills = FormAnswerPlace.RequestedDate, Label = words };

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
    public FormQuestionShape ToShape() => new(Kind, Fills, IsRequired)
    {
        Limits = Limits,
        CustomFieldId = CustomFieldId,
        IsSectionPicker = IsSectionPicker,
        Options = Options.Select(option => option.ToShape()).ToList(),
        ShownFor = ShownFor,
    };

    /// <summary>Has the answer fill <paramref name="place" />, which is no Custom field; the options stay as they are.</summary>
    public void Fill(FormAnswerPlace place)
    {
        (Fills, CustomFieldId) = (place, null);
        Options = Options.Select(option => option with { FieldOptionId = null }).ToList();
    }

    /// <summary>Has the answer fill <paramref name="field" />, whose options a single choice takes over, keeping the keys, Tags and sections of those with the same words.</summary>
    public void Fill(CustomFieldSummary field)
    {
        Fill(FormAnswerPlace.CustomField);
        CustomFieldId = field.Id;
        Follow(field);
    }

    /// <summary>Offers the options <paramref name="field" />, which the question fills, has now, in their order; only a single choice on a Dropdown changes.</summary>
    public void Follow(CustomFieldSummary field)
    {
        if (Kind != FormQuestionKind.SingleChoice || field.Kind != CustomFieldKind.Dropdown)
            return;

        List<FormOptionForm> left = Options.ToList();
        List<FormOptionForm> followed = new();
        foreach (CustomFieldOptionSummary option in field.Options)
        {
            FormOptionForm? held = left.Find(item => item.FieldOptionId == option.Id)
                                   ?? left.Find(item => item.FieldOptionId is null && string.Equals(item.Name.Trim(), option.Name, StringComparison.OrdinalIgnoreCase));
            if (held is not null)
                left.Remove(held);

            followed.Add((held ?? FormOptionForm.New()) with { Name = option.Name, FieldOptionId = option.Id });
        }

        if (!followed.SequenceEqual(Options))
            Options = followed;
    }

    /// <summary>Makes the question one of <paramref name="kind" />, keeping of its limits, options, Required and picking the section what that kind has.</summary>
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
        IsSectionPicker &= kind.CanPickSection();
        Fill(kind == FormQuestionKind.Files ? FormAnswerPlace.Attachments : FormAnswerPlace.Unlinked);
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
        CustomFieldId = question.CustomFieldId,
        IsSectionPicker = question.IsSectionPicker,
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
