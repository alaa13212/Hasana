using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>One question or heading of a Form as it is saved.</summary>
public sealed class FormQuestionForm
{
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

    /// <summary>What the question asks for, apart from its words.</summary>
    public FormQuestionShape ToShape() => new(Kind, Fills, IsRequired);

    /// <summary>The question <paramref name="question" />, to be changed.</summary>
    public static FormQuestionForm From(FormQuestionView question) => new()
    {
        Id = question.Id,
        Kind = question.Kind,
        Fills = question.Fills,
        Label = question.Label,
        HelpText = question.HelpText,
        IsRequired = question.IsRequired,
    };
}
