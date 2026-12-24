using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>The texts and questions of a Form as they are saved, all together.</summary>
public sealed class FormContentForm : ICompositeForm
{
    public long FormId { get; set; }

    [ValidDisplayName(Refusal.MissingFormName)]
    public string Name { get; set; } = string.Empty;

    /// <summary>The Rich text above the questions; empty for none.</summary>
    public string Introduction { get; set; } = string.Empty;

    /// <summary>The plain text shown after sending; empty for none.</summary>
    [MaxTextLength(Refusal.AfterSendingTooLong, Form.MAX_AFTER_SENDING_LENGTH)]
    public string AfterSending { get; set; } = string.Empty;

    /// <summary>The questions and headings, in the order they are asked.</summary>
    [MaxCount(Refusal.TooManyFormQuestions, Form.MAX_QUESTIONS)]
    public List<FormQuestionForm> Questions { get; set; } = new();

    IEnumerable<object> ICompositeForm.Parts => Questions;

    /// <summary>The content of <paramref name="form" />, to be changed.</summary>
    public static FormContentForm From(FormBuilderView form) => new()
    {
        FormId = form.Id,
        Name = form.Name,
        Introduction = form.Introduction,
        AfterSending = form.AfterSending,
        Questions = form.Questions.Select(FormQuestionForm.From).ToList(),
    };
}
