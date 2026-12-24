using Hasana.Domain.Extensions;

namespace Hasana.Domain.Forms;

/// <summary>What a question asks for and when, apart from its words.</summary>
public readonly record struct FormQuestionShape(FormQuestionKind Kind, FormAnswerPlace Fills, bool IsRequired)
{
    public FormAnswerLimits Limits { get; init; }

    /// <summary>The options the answer is picked among; none for a kind without.</summary>
    public IReadOnlyList<FormOptionShape> Options { get; init; } = [];

    /// <summary>The options of an earlier question that show this one when any is picked; none when it always shows.</summary>
    public IReadOnlyList<Guid> ShownFor { get; init; } = [];

    /// <summary>
    ///     Whether the kind is known, can fill what the question fills, may be required as it is, and has the limits and options it may have; the question
    ///     for the task's name is always required and always shows.
    /// </summary>
    public bool IsValid => Limits.Fit(Kind) && HasValidOptions && Fills switch
    {
        FormAnswerPlace.Name => Kind == FormQuestionKind.ShortText && IsRequired && ShownFor.Count == 0,
        FormAnswerPlace.RequestedDate => Kind == FormQuestionKind.Date,
        FormAnswerPlace.Attachments => Kind == FormQuestionKind.Files,
        FormAnswerPlace.Description => Enum.IsDefined(Kind) && Kind != FormQuestionKind.Files && !(Kind == FormQuestionKind.Heading && IsRequired),
        _ => false,
    };

    private bool HasValidOptions => Kind switch
    {
        FormQuestionKind.YesNo => Options.Select(option => option.IsYes).SequenceEqual([true, false]),
        _ when Kind.HasWordedOptions() => Options.Count is > 0 and <= FormQuestion.MAX_OPTIONS && Options.All(option => option.IsYes is null),
        _ => Options.Count == 0,
    };
}
