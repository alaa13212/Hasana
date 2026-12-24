using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Forms;

/// <summary>What a question asks for and when, apart from its words.</summary>
public readonly record struct FormQuestionShape(FormQuestionKind Kind, FormAnswerPlace Fills, bool IsRequired)
{
    public FormAnswerLimits Limits { get; init; }

    /// <summary>The id of the Custom field the answer fills; null for none.</summary>
    public long? CustomFieldId { get; init; }

    /// <summary>Whether the option picked says which section the task goes in.</summary>
    public bool IsSectionPicker { get; init; }

    /// <summary>The options the answer is picked among; none for a kind without.</summary>
    public IReadOnlyList<FormOptionShape> Options { get; init; } = [];

    /// <summary>The options of an earlier question that show this one when any is picked; none when it always shows.</summary>
    public IReadOnlyList<Guid> ShownFor { get; init; } = [];

    /// <summary>
    ///     Whether the kind is known, can fill what the question fills, may be required and pick the section as it does, and has the limits and options it may have; the question
    ///     for the task's name is always required and always shows.
    /// </summary>
    public bool IsValid => Limits.Fit(Kind) && HasValidOptions && (!IsSectionPicker || Kind.CanPickSection()) && CustomFieldId is not null == (Fills == FormAnswerPlace.CustomField) && Fills switch
    {
        FormAnswerPlace.Name => Kind == FormQuestionKind.ShortText && IsRequired && ShownFor.Count == 0,
        FormAnswerPlace.RequestedDate => Kind == FormQuestionKind.Date,
        FormAnswerPlace.Attachments => Kind == FormQuestionKind.Files,
        FormAnswerPlace.Description => Kind == FormQuestionKind.LongText,
        FormAnswerPlace.CustomField => Kind.FieldKind() is not null,
        FormAnswerPlace.Unlinked => Enum.IsDefined(Kind) && Kind != FormQuestionKind.Files && !(Kind == FormQuestionKind.Heading && IsRequired),
        _ => false,
    };

    /// <summary>Whether the options set those of a Dropdown field.</summary>
    private bool IsOnDropdown => Fills == FormAnswerPlace.CustomField && Kind.FieldKind() == CustomFieldKind.Dropdown;

    private bool HasValidOptions => Options.Count(option => option.FieldOptionId is not null) == (IsOnDropdown ? Options.Count : 0) && Kind switch
    {
        FormQuestionKind.YesNo => Options.Select(option => option.IsYes).SequenceEqual([true, false]),
        _ when Kind.HasWordedOptions() => Options.Count > 0 && (IsOnDropdown || Options.Count <= FormQuestion.MAX_OPTIONS) && Options.All(option => option.IsYes is null),
        _ => Options.Count == 0,
    };
}
