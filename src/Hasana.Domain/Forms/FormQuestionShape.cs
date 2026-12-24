namespace Hasana.Domain.Forms;

/// <summary>What a question asks for, apart from its words.</summary>
public readonly record struct FormQuestionShape(FormQuestionKind Kind, FormAnswerPlace Fills, bool IsRequired)
{
    /// <summary>Whether the kind is known, can fill what the question fills and may be required as it is; the question for the task's name always is.</summary>
    public bool IsValid => Fills switch
    {
        FormAnswerPlace.Name => Kind == FormQuestionKind.ShortText && IsRequired,
        FormAnswerPlace.RequestedDate => Kind == FormQuestionKind.Date,
        FormAnswerPlace.Description => Enum.IsDefined(Kind) && !(Kind == FormQuestionKind.Heading && IsRequired),
        _ => false,
    };
}
