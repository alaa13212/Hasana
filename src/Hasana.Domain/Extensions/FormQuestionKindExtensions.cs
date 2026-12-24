using Hasana.Domain.Forms;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Extensions;

/// <summary>What the kinds of question have in common.</summary>
public static class FormQuestionKindExtensions
{
    /// <summary>Whether the answer is picked among options, which later questions may depend on.</summary>
    public static bool HasOptions(this FormQuestionKind kind) => kind == FormQuestionKind.YesNo || kind.HasWordedOptions();

    /// <summary>Whether the editor of the Form writes the options.</summary>
    public static bool HasWordedOptions(this FormQuestionKind kind) => kind is FormQuestionKind.SingleChoice or FormQuestionKind.MultipleChoice;

    /// <summary>The most characters any answer of <paramref name="kind" /> may have; 0 for a kind not answered in text.</summary>
    public static int TextRoom(this FormQuestionKind kind) => kind switch
    {
        FormQuestionKind.ShortText => TaskItem.MAX_NAME_LENGTH,
        FormQuestionKind.LongText => TaskItem.MAX_DESCRIPTION_LENGTH,
        _ => 0,
    };
}
