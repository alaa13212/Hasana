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

    /// <summary>Whether an answer names one option, which may say which section the task goes in.</summary>
    public static bool CanPickSection(this FormQuestionKind kind) => kind is FormQuestionKind.SingleChoice or FormQuestionKind.YesNo;

    /// <summary>The kind of Custom field an answer of <paramref name="kind" /> can fill; null for none.</summary>
    public static CustomFieldKind? FieldKind(this FormQuestionKind kind) => kind switch
    {
        FormQuestionKind.ShortText => CustomFieldKind.Text,
        FormQuestionKind.Number => CustomFieldKind.Number,
        FormQuestionKind.Date => CustomFieldKind.Date,
        FormQuestionKind.Duration => CustomFieldKind.Duration,
        FormQuestionKind.SingleChoice or FormQuestionKind.YesNo => CustomFieldKind.Dropdown,
        _ => null,
    };

    /// <summary>Whether an answer may be a part of the task's name.</summary>
    public static bool CanNameTask(this FormQuestionKind kind) =>
        kind is FormQuestionKind.ShortText or FormQuestionKind.Number or FormQuestionKind.SingleChoice or FormQuestionKind.YesNo or FormQuestionKind.Date or FormQuestionKind.Duration;

    /// <summary>The most characters any answer of <paramref name="kind" /> may have; 0 for a kind not answered in text.</summary>
    public static int TextRoom(this FormQuestionKind kind) => kind switch
    {
        FormQuestionKind.ShortText => TaskItem.MAX_NAME_LENGTH,
        FormQuestionKind.LongText => TaskItem.MAX_DESCRIPTION_LENGTH,
        _ => 0,
    };
}
